using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modular.Common;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Common.User;
using Modular.Customers.IntegrationEvents;
using Modular.Notifications.Customers;
using Modular.Orders.IntegrationEvents;
using RabbitMQ.Client;
using Xunit;
using Address = Modular.Customers.IntegrationEvents.Address;
using FullName = Modular.Customers.IntegrationEvents.FullName;

namespace Modular.Notifications.IntegrationTests;

[Collection(nameof(NotificationDatabaseCollection))]
public sealed class MessageDeliveryTests
{
    private readonly NotificationDatabaseFixture _fixture;

    public MessageDeliveryTests(NotificationDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Consume_TheSameShipmentMessageTwice_LeavesOneInboxRow()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        NotificationDbContext dbContext = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();

        Guid messageId = Guid.NewGuid();
        OrderShippedIntegrationEvent shippedEvent = new()
        {
            OrderId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            ShippedDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Products = [("Widget", 2u, Price.Create(9.99m).Value)],
            TotalAmounts = Price.Create(19.98m).Value,
        };

        await app.Publisher.PublishAsync(shippedEvent, messageId);
        await app.Publisher.PublishAsync(shippedEvent, messageId);
        await Task.Delay(TimeSpan.FromSeconds(3));

        string orderId = shippedEvent.OrderId.ToString();
        List<InboxMessage> rows = await dbContext.InboxMessages.AsNoTracking()
            .Where(m => m.Payload.Contains(orderId))
            .ToListAsync();

        Assert.Equal(messageId, Assert.Single(rows).Id);
    }

    [Fact]
    public async Task Consume_AnOlderCustomerVersionAfterANewerOne_ChangesNothing()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        NotificationDbContext dbContext = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();

        Guid customerId = Guid.NewGuid();
        Address address = new("123 Main St", "Springfield", "IL", "62704");
        ContactInfo contact = new($"{customerId:N}@example.com", null, PrimaryContactType.Email);

        await app.Publisher.PublishAsync(new CustomerChanged(customerId, 3, new FullName("Newer", null, "Name"),
            address, address, contact));
        await app.Publisher.PublishAsync(new CustomerChanged(customerId, 2, new FullName("Older", null, "Name"),
            address, address, contact));
        await Task.Delay(TimeSpan.FromSeconds(3));

        Customer customer = await dbContext.Customers.AsNoTracking().SingleAsync(c => c.Id == customerId);
        Assert.Equal("Newer", customer.FullName.FirstName);
        Assert.Equal(3, customer.Version);
    }

    [Fact]
    public async Task Consume_AMessageThatAlwaysFails_IsDeadLetteredAfterFiveAttemptsWithALogAndAMetric()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync();

        AttemptCounter counter = new();
        CapturingLoggerProvider logs = new();
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging(builder => builder.AddProvider(logs))
            .AddSingleton(counter)
            .AddScoped<AlwaysFailingConsumer>()
            .BuildServiceProvider();

        string queue = RabbitMqIntegrationEventNaming.QueueFor(typeof(AlwaysFailingConsumer));
        long deadLettered = 0;
        using MeterListener meter = new();
        meter.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Name == "messaging.rabbitmq.dead_lettered")
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meter.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (Equals(tag.Value, queue))
                {
                    Interlocked.Add(ref deadLettered, value);
                }
            }
        });
        meter.Start();

        RabbitMqConsumerOptions consumerOptions = new()
        {
            RetryDelays = Enumerable.Repeat(TimeSpan.FromMilliseconds(50), 4).ToArray()
        };
        RabbitMqConsumerHostedService<AlwaysFailingConsumer> host = new(app.Connection,
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<RabbitMqConsumerHostedService<AlwaysFailingConsumer>>>(),
            Options.Create(consumerOptions));

        await host.StartAsync(CancellationToken.None);

        Guid messageId = Guid.NewGuid();
        await app.Publisher.PublishAsync(new AlwaysFailingMessage("boom"), messageId);

        await using IChannel channel = await app.Connection.CreateChannelAsync();
        BasicGetResult? deadLetter = await Eventually.WaitForAsync(() => channel.BasicGetAsync($"{queue}.dlq", autoAck: true));

        await host.StopAsync(CancellationToken.None);

        Assert.NotNull(deadLetter);
        Assert.Equal(messageId.ToString(), deadLetter.BasicProperties.MessageId);
        Assert.Equal(5, counter.Attempts);
        Assert.Equal(1, Interlocked.Read(ref deadLettered));
        Assert.Contains(logs.Errors, message => message.Contains(messageId.ToString()) && message.Contains("dead-lettering"));
    }

    [Fact]
    public void ConsumerRetries_PauseOneFiveFifteenAndThirtySecondsByDefault()
    {
        Assert.Equal([1, 5, 15, 30], new RabbitMqConsumerOptions().RetryDelays.Select(d => d.TotalSeconds));
    }

    public sealed record AlwaysFailingMessage(string Value);

    public sealed class AttemptCounter
    {
        public int Attempts { get; set; }
    }

    public sealed class AlwaysFailingConsumer(AttemptCounter counter) : IIntegrationEventConsumer<AlwaysFailingMessage>
    {
        public Task ConsumeAsync(AlwaysFailingMessage message, CancellationToken cancellationToken)
        {
            counter.Attempts++;
            throw new InvalidOperationException("This message always fails.");
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Errors { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }
}
