using System.Text.Json;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Modular.Catalog.IntegrationEvents;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Orders.Infrastructure.BackgroundJobs;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Orders.UseCases.Orders.Place;
using Modular.Orders.UseCases.Orders.StockRejected;
using Modular.Orders.UseCases.Orders.StockReserved;
using Modular.Orders.UseCases.Products.Changed;
using Modular.Warehouse.IntegrationEvents;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace Modular.Orders.IntegrationTests;

internal sealed class TestClock : TimeProvider
{
    private TimeSpan _offset;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;

    public void Advance(TimeSpan time) => _offset += time;
}

internal sealed record Received<TMessage>(TMessage Message, string? MessageId);

public sealed class OrdersFixture : IAsyncLifetime
{
    internal static readonly ShippingAddress Address = new("123 Main St", "Springfield", "IL", "62704");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("eshop")
        .Build();

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .Build();

    private ServiceProvider _services = null!;
    private IConnection _connection = null!;
    private List<IHostedService> _hostedServices = [];

    internal TestClock Clock { get; } = new();

    internal IOrderStore Store => _services.GetRequiredService<IOrderStore>();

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
        services.RegisterOrderModule(configuration);
        services.AddOrderConsumers();
        services.AddOrderStore(configuration);
        services.AddScoped<CheckWaitingOrdersJob>();
        _services = services.BuildServiceProvider();
        _hostedServices = _services.GetServices<IHostedService>().ToList();
        await Store.Storage.ApplyAllConfiguredChangesToDatabaseAsync();

        foreach (IHostedService hostedService in _hostedServices)
        {
            await hostedService.StartAsync(CancellationToken.None);
        }
    }

    public async Task DisposeAsync()
    {
        foreach (IHostedService hostedService in _hostedServices)
        {
            await hostedService.StopAsync(CancellationToken.None);
        }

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

    internal async Task<string> AddProductAsync(decimal price, string name = "Desk mat")
    {
        string sku = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        await ChangeProductAsync(sku, name, price, 1);

        return sku;
    }

    internal Task ChangeProductAsync(string sku, string name, decimal price, long version) =>
        RunAsync<ProductChangedEventHandler>(handler =>
            handler.ConsumeAsync(new ProductChangedIntegrationEvent(sku, name, "Description.", price, version), CancellationToken.None));

    internal static PlaceOrderCommand Command(Guid orderId, Guid customerId, params PlaceOrderItem[] items) =>
        new(orderId, customerId, items, "Ana Doe", Address);

    internal async Task<OrderView> PlaceAsync(Guid? customerId = null, string recipient = "Ana Doe")
    {
        string sku = await AddProductAsync(10m);
        PlaceOrderCommand command = Command(Guid.NewGuid(), customerId ?? Guid.NewGuid(), new PlaceOrderItem(sku, 2, 10m)) with { Recipient = recipient };
        var placed = await RunAsync<PlaceOrderCommandHandler, ErrorOr.ErrorOr<PlacedOrder>>(handler => handler.Handle(command, CancellationToken.None));

        Assert.False(placed.IsError);

        return placed.Value.Order;
    }

    internal Task ReserveAsync(Guid orderId) => RunAsync<StockReservedHandler>(handler =>
        handler.ConsumeAsync(new StockReservedIntegrationEvent(orderId), CancellationToken.None));

    internal Task RejectAsync(Guid orderId, params string[] missingSkus) => RunAsync<StockReservationRejectedHandler>(handler =>
        handler.ConsumeAsync(new StockReservationRejectedIntegrationEvent(orderId, missingSkus), CancellationToken.None));

    internal async Task AppendAsync(Guid orderId, object @event)
    {
        await using IDocumentSession session = Store.LightweightSession();
        session.Events.Append(orderId, @event);
        await session.SaveChangesAsync();
    }

    internal async Task<OrderView?> FindAsync(Guid orderId)
    {
        await using IQuerySession session = Store.QuerySession();

        return await session.LoadAsync<OrderView>(orderId);
    }

    internal async Task<JasperFx.Events.IEvent[]> EventsAsync(Guid orderId)
    {
        await using IQuerySession session = Store.QuerySession();

        return (await session.Events.FetchStreamAsync(orderId)).ToArray();
    }

    internal async Task<Func<Func<TMessage, bool>, Task<Received<TMessage>?>>> ListenAsync<TMessage>() where TMessage : class
    {
        IChannel channel = await _connection.CreateChannelAsync();
        string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(typeof(TMessage));
        string queue = $"orders-test-{Guid.NewGuid():N}";

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(queue, exchange, routingKey: string.Empty);

        return async isExpected =>
        {
            DateTime giveUpAt = DateTime.UtcNow.AddSeconds(30);

            while (DateTime.UtcNow < giveUpAt)
            {
                BasicGetResult? result = await channel.BasicGetAsync(queue, autoAck: true);

                if (result is null)
                {
                    await Task.Delay(100);
                    continue;
                }

                TMessage message = JsonSerializer.Deserialize<TMessage>(result.Body.Span, RabbitMqJsonOptions.Default)!;

                if (isExpected(message))
                {
                    return new Received<TMessage>(message, result.BasicProperties.MessageId);
                }
            }

            return null;
        };
    }
}

[CollectionDefinition(nameof(OrdersCollection))]
public sealed class OrdersCollection : ICollectionFixture<OrdersFixture>
{
}
