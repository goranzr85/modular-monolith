using System.Text.Json;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Orders.IntegrationEvents;
using Modular.Payments.Gateway;
using Modular.Payments.Infrastructure;
using Modular.Payments.Infrastructure.BackgroundJobs;
using Modular.Payments.IntegrationEvents;
using Modular.Payments.Models;
using Modular.Payments.UseCases.Cancel;
using Modular.Payments.UseCases.ClientSecret;
using Modular.Payments.UseCases.FakeResult;
using Modular.Payments.UseCases.Request;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace Modular.Payments.IntegrationTests;

internal sealed class TestClock : TimeProvider
{
    private TimeSpan _offset;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;

    public void Advance(TimeSpan time) => _offset += time;
}

internal sealed class TestGateway : IPaymentGateway
{
    private readonly FakePaymentGateway _fake = new();

    public bool IsUnavailable { get; set; }
    public bool IsPaidAtTheGateway { get; set; }
    public Func<Task>? WhileCreating { get; set; }
    public List<(string Call, string GatewayPaymentId)> Calls { get; } = [];

    public async Task<GatewayPayment> CreatePaymentAsync(Guid orderId, decimal amount, CancellationToken cancellationToken)
    {
        if (WhileCreating is { } interrupt)
        {
            WhileCreating = null;
            await interrupt();
        }

        return await _fake.CreatePaymentAsync(orderId, amount, cancellationToken);
    }

    public Task<CancellationAnswer> CancelPaymentAsync(string gatewayPaymentId, CancellationToken cancellationToken)
    {
        Record("cancel", gatewayPaymentId);

        return Task.FromResult(IsPaidAtTheGateway ? CancellationAnswer.AlreadyPaid : CancellationAnswer.Canceled);
    }

    public Task<string> RefundAsync(Guid orderId, string gatewayPaymentId, CancellationToken cancellationToken)
    {
        Record("refund", gatewayPaymentId);

        return _fake.RefundAsync(orderId, gatewayPaymentId, cancellationToken);
    }

    private void Record(string call, string gatewayPaymentId)
    {
        Calls.Add((call, gatewayPaymentId));

        if (IsUnavailable)
        {
            throw new HttpRequestException("The gateway is unavailable.");
        }
    }
}

public sealed class PaymentsFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("eshop")
        .Build();

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .Build();

    private ServiceProvider _services = null!;
    private IConnection _connection = null!;

    internal TestClock Clock { get; } = new();

    internal TestGateway Gateway { get; } = new();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _rabbit.StartAsync());

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:eshop"] = _postgres.GetConnectionString()
            })
            .Build();

        _connection = await new ConnectionFactory { Uri = new Uri(_rabbit.GetConnectionString()) }.CreateConnectionAsync();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(_connection);
        services.AddSingleton<IIntegrationEventPublisher, RabbitMqIntegrationEventPublisher>();
        services.RegisterPaymentsModule(configuration);
        services.RegisterPaymentsBackgroundJobs();
        services.AddSingleton<IPaymentGateway>(Gateway);
        services.AddScoped<RequestPaymentHandler>();
        services.AddScoped<CancelPaymentHandler>();
        services.AddScoped<CallGatewayJob>();
        services.AddScoped<ReportFakeRefundsJob>();
        services.AddScoped<ProcessOutboxMessagesJob>();
        _services = services.BuildServiceProvider();

        await RunAsync<PaymentsDbContext>(dbContext => dbContext.Database.MigrateAsync());
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
        await _rabbit.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    internal async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> action) where TService : notnull
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();

        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    internal Task RunAsync<TService>(Func<TService, Task> action) where TService : notnull =>
        RunAsync<TService, bool>(async service =>
        {
            await action(service);
            return true;
        });

    internal Task RequestAsync(Guid orderId, Guid customerId, decimal amount = 20m) =>
        RunAsync<RequestPaymentHandler>(handler => handler.ConsumeAsync(new RequestPayment(orderId, customerId, amount), CancellationToken.None));

    internal Task CancelAsync(Guid orderId, Guid customerId) => RunAsync<CancelPaymentHandler>(handler =>
        handler.ConsumeAsync(new OrderCanceledIntegrationEvent(orderId, customerId, CancellationReason.CanceledByCustomer, [], false, [], 20m),
            CancellationToken.None));

    internal Task<ErrorOr<string>> ClientSecretAsync(Guid orderId, Guid customerId) =>
        RunAsync<GetClientSecretCommandHandler, ErrorOr<string>>(handler =>
            handler.Handle(new GetClientSecretCommand(orderId, customerId), CancellationToken.None));

    internal Task<ErrorOr<Unit>> FakeResultAsync(Guid orderId, Guid customerId, bool succeeded) =>
        RunAsync<ReportFakeResultCommandHandler, ErrorOr<Unit>>(handler =>
            handler.Handle(new ReportFakeResultCommand(orderId, customerId, succeeded), CancellationToken.None));

    internal async Task ReportAsync(Guid orderId, GatewayOutcome outcome)
    {
        string gatewayPaymentId = (await FindAsync(orderId)).GatewayPaymentId!;
        await RunAsync<GatewayResultRecorder>(recorder => recorder.RecordAsync(new GatewayResult(gatewayPaymentId, outcome), CancellationToken.None));
    }

    internal Task CallGatewayAsync() => RunAsync<CallGatewayJob>(job => job.CallAsync(CancellationToken.None));

    internal Task ReportFakeRefundsAsync() => RunAsync<ReportFakeRefundsJob>(job => job.ReportAsync(CancellationToken.None));

    internal Task ProcessOutboxAsync() => RunAsync<ProcessOutboxMessagesJob>(job => job.Execute(null!));

    internal Task<Payment> FindAsync(Guid orderId) => RunAsync<PaymentsDbContext, Payment>(dbContext =>
        dbContext.Payments.AsNoTracking().SingleAsync(p => p.OrderId == orderId));

    internal Task<List<OutboxMessage>> OutboxAsync(Guid orderId) => RunAsync<PaymentsDbContext, List<OutboxMessage>>(dbContext =>
        dbContext.OutboxMessages.AsNoTracking().Where(m => m.Content.Contains(orderId.ToString())).ToListAsync());

    internal async Task<(Guid OrderId, Guid CustomerId)> StartedPaymentAsync()
    {
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();
        await RequestAsync(orderId, customerId);
        Assert.False((await ClientSecretAsync(orderId, customerId)).IsError);

        return (orderId, customerId);
    }

    internal async Task<(Guid OrderId, Guid CustomerId)> PaidPaymentAsync()
    {
        (Guid orderId, Guid customerId) = await StartedPaymentAsync();
        Assert.False((await FakeResultAsync(orderId, customerId, true)).IsError);

        return (orderId, customerId);
    }

    internal async Task<Func<Task<List<(PaymentSucceededIntegrationEvent Message, string? MessageId)>>>> ListenAsync()
    {
        IChannel channel = await _connection.CreateChannelAsync();
        string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(typeof(PaymentSucceededIntegrationEvent));

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true);
        QueueDeclareOk queue = await channel.QueueDeclareAsync(string.Empty, durable: false, exclusive: true, autoDelete: true);
        await channel.QueueBindAsync(queue.QueueName, exchange, routingKey: string.Empty);

        return async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            List<(PaymentSucceededIntegrationEvent Message, string? MessageId)> received = [];

            while (await channel.BasicGetAsync(queue.QueueName, autoAck: true) is { } result)
            {
                received.Add((JsonSerializer.Deserialize<PaymentSucceededIntegrationEvent>(result.Body.Span, RabbitMqJsonOptions.Default)!,
                    result.BasicProperties.MessageId));
            }

            return received;
        };
    }
}

[CollectionDefinition(nameof(PaymentsCollection))]
public sealed class PaymentsCollection : ICollectionFixture<PaymentsFixture>
{
}
