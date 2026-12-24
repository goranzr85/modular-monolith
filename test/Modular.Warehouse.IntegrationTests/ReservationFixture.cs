using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Orders.IntegrationEvents;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Reservations.Release;
using Modular.Warehouse.UseCases.Reservations.Reserve;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace Modular.Warehouse.IntegrationTests;

public sealed class ReservationFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("eshop")
        .Build();

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .Build();

    private ServiceProvider _services = null!;
    private IConnection _connection = null!;
    private List<IHostedService> _hostedServices = [];

    public IServiceProvider Services => _services;

    internal IWarehouseStore Store => _services.GetRequiredService<IWarehouseStore>();

    internal IIntegrationEventPublisher Publisher => _services.GetRequiredService<IIntegrationEventPublisher>();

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
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_connection);
        services.AddSingleton<IIntegrationEventPublisher, RabbitMqIntegrationEventPublisher>();
        services.AddWarehouse(configuration);
        services.AddWarehouseConsumers(configuration);
        _services = services.BuildServiceProvider();
        _hostedServices = _services.GetServices<IHostedService>().ToList();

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

    internal async Task<string> SeedAsync(uint quantity)
    {
        string sku = WarehouseTestHelpers.NewSku();
        await WarehouseTestHelpers.SeedProductAsync(Store, sku, initialQuantity: quantity);

        return sku;
    }

    internal async Task<Product> LoadAsync(string sku)
    {
        await using var session = Store.QuerySession();

        return (await session.LoadAsync<Product>(sku))!;
    }

    internal async Task<object[]> EventsAsync(Guid orderId)
    {
        await using var session = Store.QuerySession();

        return (await session.Events.FetchStreamAsync(orderId.ToString())).Select(e => e.Data).ToArray();
    }

    internal async Task ReserveAsync(Guid orderId, params (string Sku, uint Quantity)[] items)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReserveStockHandler>()
            .ConsumeAsync(Request(orderId, items), CancellationToken.None);
    }

    internal async Task CancelAsync(Guid orderId)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReleaseStockHandler>()
            .ConsumeAsync(Cancellation(orderId), CancellationToken.None);
    }

    internal static ReserveStock Request(Guid orderId, params (string Sku, uint Quantity)[] items) =>
        new(orderId, items.Select(item => new ReserveStockItem(item.Sku, item.Quantity)).ToArray());

    internal static OrderCanceledIntegrationEvent Cancellation(Guid orderId) =>
        new(orderId, Guid.NewGuid(), CancellationReason.CanceledByCustomer, [], false, [], 0);

    internal async Task<Func<Task<BasicGetResult?>>> ListenAsync<TMessage>()
    {
        IChannel channel = await _connection.CreateChannelAsync();
        string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(typeof(TMessage));
        string queue = $"reservation-test-{Guid.NewGuid():N}";

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(queue, exchange, routingKey: string.Empty);

        return () => channel.BasicGetAsync(queue, autoAck: true);
    }
}
