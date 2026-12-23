using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Modular.Common;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Common.User;
using Modular.Customers.Infrastructure;
using Modular.Customers.Infrastructure.BackgroundJobs;
using Modular.Customers.IntegrationEvents;
using Modular.Customers.Models;
using Modular.Customers.UseCases.Change;
using Modular.Customers.UseCases.Create;
using Newtonsoft.Json;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace Modular.Customers.IntegrationTests;

public sealed record UnmappedEvent(string Value) : IDomainEvent;

public sealed class OutboxDeliveryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgresContainer = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("eshop")
        .Build();

    private readonly RabbitMqContainer _rabbitContainer = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .Build();

    private ServiceProvider _provider = null!;
    private IConnection _connection = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgresContainer.StartAsync(), _rabbitContainer.StartAsync());

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:eshop"] = _postgresContainer.GetConnectionString()
            })
            .Build();

        _connection = await new ConnectionFactory { Uri = new Uri(_rabbitContainer.GetConnectionString()) }
            .CreateConnectionAsync();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<IHostApplicationLifetime, NoopHostApplicationLifetime>();
        services.RegisterCustomerModule(configuration);
        services.RegisterCustomersBackgroundJobs();
        services.AddSingleton(_connection);
        services.AddSingleton<IIntegrationEventPublisher, RabbitMqIntegrationEventPublisher>();
        _provider = services.BuildServiceProvider();

        await using AsyncServiceScope scope = _provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CustomerDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
        await _rabbitContainer.DisposeAsync();
        await _postgresContainer.DisposeAsync();
    }

    [Fact]
    public async Task Execute_WithAnEventWithoutAMapping_RecordsItAsFailedAndPublishesTheNextOne()
    {
        Guid unmappedId = Guid.NewGuid();
        await using (AsyncServiceScope seedScope = _provider.CreateAsyncScope())
        {
            CustomerDbContext seedContext = seedScope.ServiceProvider.GetRequiredService<CustomerDbContext>();
            seedContext.OutboxMessages.Add(new OutboxMessage
            {
                Id = unmappedId,
                Type = nameof(UnmappedEvent),
                Content = JsonConvert.SerializeObject(new UnmappedEvent("x"),
                    new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.All }),
                OccurredOnUtc = DateTime.UtcNow.AddMinutes(-1)
            });
            await seedContext.SaveChangesAsync();
        }

        Guid customerId = await CreateCustomerAsync();
        (IChannel channel, string queue) = await BindAsync();

        await RunJobAsync();

        OutboxMessage failed = await OutboxMessageAsync(m => m.Id == unmappedId);
        Assert.NotNull(failed.ProcessedOnUtc);
        Assert.Contains("Unknown domain event type", failed.Error);
        Assert.Contains(await ReceiveAllAsync(channel, queue), m => m.Message.CustomerId == customerId);
    }

    [Fact]
    public async Task Execute_PublishingTheSameRowAgain_SendsTheSameMessageId()
    {
        Guid customerId = await CreateCustomerAsync();
        (IChannel channel, string queue) = await BindAsync();

        await RunJobAsync();

        await using (AsyncServiceScope scope = _provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CustomerDbContext>().OutboxMessages
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.ProcessedOnUtc, (DateTime?)null));
        }

        await RunJobAsync();

        OutboxMessage row = await OutboxMessageAsync(m => m.Content.Contains(customerId.ToString()));
        List<(string? MessageId, CustomerChanged Message)> received = await ReceiveAllAsync(channel, queue);

        Assert.Equal(2, received.Count);
        Assert.All(received, m => Assert.Equal(row.Id.ToString(), m.MessageId));
    }

    [Fact]
    public async Task Execute_PublishesInOrderOfTime_WithGrowingVersions()
    {
        Guid customerId = await CreateCustomerAsync();

        await using (AsyncServiceScope scope = _provider.CreateAsyncScope())
        {
            ErrorOr.ErrorOr<Unit> result = await scope.ServiceProvider.GetRequiredService<ChangeCustomerCommandHandler>()
                .Handle(new ChangeCustomerCommand(customerId, "Changed", null, "Name",
                    new AddressDto("1 New St", "Austin", "73301", "TX"), null, $"{customerId:N}@example.com", null,
                    PrimaryContactType.Email), CancellationToken.None);
            Assert.False(result.IsError);
        }

        (IChannel channel, string queue) = await BindAsync();

        await RunJobAsync();

        List<CustomerChanged> received = (await ReceiveAllAsync(channel, queue)).Select(m => m.Message).ToList();

        Assert.True(received.Count > 1);
        Assert.Equal(Enumerable.Range(1, received.Count).Select(v => (long)v), received.Select(m => m.Version));
        Assert.Equal("Changed", received[^1].FullName.FirstName);
        Assert.Equal("1 New St", received[^1].Address.Street);
    }

    [Fact]
    public async Task Execute_WhileTheBrokerIsStopped_SkipsNothingAndPublishesAfterItReturns()
    {
        Guid first = await CreateCustomerAsync();
        Guid second = await CreateCustomerAsync();

        await _rabbitContainer.ExecAsync(["rabbitmqctl", "stop_app"]);
        await RunJobAsync();

        await using (AsyncServiceScope scope = _provider.CreateAsyncScope())
        {
            CustomerDbContext dbContext = scope.ServiceProvider.GetRequiredService<CustomerDbContext>();
            Assert.Equal(2, await dbContext.OutboxMessages.CountAsync(m => m.ProcessedOnUtc == null && m.Error == null));
        }

        await _rabbitContainer.ExecAsync(["rabbitmqctl", "start_app"]);
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!_connection.IsOpen && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200);
        }

        (IChannel channel, string queue) = await BindAsync();

        await RunJobAsync();

        List<Guid> received = (await ReceiveAllAsync(channel, queue)).Select(m => m.Message.CustomerId).ToList();
        Assert.Equal([first, second], received);
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();

        ErrorOr.ErrorOr<CreateCustomerResponse> result = await scope.ServiceProvider
            .GetRequiredService<CreateCustomerCommandHandler>()
            .Handle(new CreateCustomerCommand("John", null, "Doe", new AddressDto("123 Main St", "Springfield", "62704", "IL"),
                null, $"{Guid.NewGuid():N}@example.com", null, PrimaryContactType.Email), CancellationToken.None);

        Assert.False(result.IsError);

        return result.Value.CustomerId;
    }

    private async Task RunJobAsync()
    {
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();

        await ActivatorUtilities.CreateInstance<ProcessOutboxMessagesJob>(scope.ServiceProvider).Execute(null!);
    }

    private async Task<OutboxMessage> OutboxMessageAsync(System.Linq.Expressions.Expression<Func<OutboxMessage, bool>> predicate)
    {
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<CustomerDbContext>().OutboxMessages
            .AsNoTracking()
            .SingleAsync(predicate);
    }

    private async Task<(IChannel Channel, string Queue)> BindAsync()
    {
        IChannel channel = await _connection.CreateChannelAsync();
        string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(typeof(CustomerChanged));

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true);
        QueueDeclareOk queue = await channel.QueueDeclareAsync(string.Empty, durable: false, exclusive: true, autoDelete: true);
        await channel.QueueBindAsync(queue.QueueName, exchange, routingKey: string.Empty);

        return (channel, queue.QueueName);
    }

    private static async Task<List<(string? MessageId, CustomerChanged Message)>> ReceiveAllAsync(IChannel channel, string queue)
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        List<(string? MessageId, CustomerChanged Message)> received = [];

        while (await channel.BasicGetAsync(queue, autoAck: true) is { } result)
        {
            received.Add((result.BasicProperties.MessageId,
                JsonSerializer.Deserialize<CustomerChanged>(result.Body.Span, RabbitMqJsonOptions.Default)!));
        }

        await channel.DisposeAsync();

        return received;
    }
}
