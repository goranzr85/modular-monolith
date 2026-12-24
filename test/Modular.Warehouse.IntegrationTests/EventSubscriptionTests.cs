using System.Collections.Concurrent;
using System.Diagnostics;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Warehouse.IntegrationEvents;
using Modular.Warehouse.UseCases.Reservations.Reserve;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace Modular.Warehouse.IntegrationTests;

public sealed class EventSubscriptionTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgresContainer = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("eshop")
        .Build();

    private readonly RabbitMqContainer _rabbitContainer = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .Build();

    private ServiceProvider _provider = null!;
    private IConnection _connection = null!;
    private List<IHostedService> _startedServices = [];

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
        services.AddSingleton(TimeProvider.System);
        services.AddWarehouse(configuration);
        services.AddWarehouseConsumers(configuration);
        services.AddSingleton(_connection);
        services.AddSingleton<IIntegrationEventPublisher, RabbitMqIntegrationEventPublisher>();
        _provider = services.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        foreach (IHostedService hostedService in _startedServices)
        {
            await hostedService.StopAsync(CancellationToken.None);
        }

        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
        await _rabbitContainer.DisposeAsync();
        await _postgresContainer.DisposeAsync();
    }

    [Fact]
    public async Task AReservation_IsPublished_AndItsTraceLinksToTheRequest()
    {
        ConcurrentQueue<Activity> publishes = new();
        using ActivitySource requests = new(nameof(EventSubscriptionTests));
        using ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name == RabbitMqTelemetry.Name || source.Name == requests.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.Kind == ActivityKind.Producer)
                {
                    publishes.Enqueue(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);

        (IChannel channel, string queue) = await BindAsync();
        string sku = WarehouseTestHelpers.NewSku();
        Guid orderId = Guid.NewGuid();
        await WarehouseTestHelpers.SeedProductAsync(_provider.GetRequiredService<IWarehouseStore>(), sku, initialQuantity: 10);

        ActivityTraceId requestTrace = await ReserveStockAsync(requests, orderId, sku, 5);
        await StartServicesAsync();

        BasicGetResult? published = await Eventually.WaitForAsync(() => channel.BasicGetAsync(queue, autoAck: true),
            TimeSpan.FromSeconds(30));

        Assert.NotNull(published);
        await using IQuerySession session = _provider.GetRequiredService<IWarehouseStore>().QuerySession();
        var events = await session.Events.FetchStreamAsync(orderId.ToString());
        Assert.Equal(events[^1].Id.ToString(), published.BasicProperties.MessageId);
        Assert.Contains(publishes, activity => activity.Links.Any(link => link.Context.TraceId == requestTrace));
    }

    [Fact]
    public async Task AReservation_MadeWhileTheBrokerIsStopped_IsPublishedAfterItReturns()
    {
        (IChannel channel, string queue) = await BindAsync();
        string sku = WarehouseTestHelpers.NewSku();
        await WarehouseTestHelpers.SeedProductAsync(_provider.GetRequiredService<IWarehouseStore>(), sku, initialQuantity: 10);
        await StartServicesAsync();

        await _rabbitContainer.ExecAsync(["rabbitmqctl", "stop_app"]);

        using ActivitySource requests = new(nameof(EventSubscriptionTests));
        await ReserveStockAsync(requests, Guid.NewGuid(), sku, 7);
        await Task.Delay(TimeSpan.FromSeconds(5));

        await _rabbitContainer.ExecAsync(["rabbitmqctl", "start_app"]);

        BasicGetResult? published = await Eventually.WaitForAsync(async () =>
            channel.IsOpen ? await channel.BasicGetAsync(queue, autoAck: true) : null, TimeSpan.FromSeconds(60));

        Assert.NotNull(published);
        Assert.Equal(typeof(StockReservedIntegrationEvent).FullName, published.BasicProperties.Type);
    }

    private async Task StartServicesAsync()
    {
        _startedServices = _provider.GetServices<IHostedService>().ToList();

        foreach (IHostedService hostedService in _startedServices)
        {
            await hostedService.StartAsync(CancellationToken.None);
        }
    }

    private async Task<ActivityTraceId> ReserveStockAsync(ActivitySource requests, Guid orderId, string sku, uint quantity)
    {
        using Activity? request = requests.StartActivity("request");
        await using AsyncServiceScope scope = _provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ReserveStockHandler>()
            .ConsumeAsync(ReservationFixture.Request(orderId, (sku, quantity)), CancellationToken.None);

        return request?.TraceId ?? default;
    }

    private async Task<(IChannel Channel, string Queue)> BindAsync()
    {
        IChannel channel = await _connection.CreateChannelAsync();
        string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(typeof(StockReservedIntegrationEvent));
        string queue = $"subscription-test-{Guid.NewGuid():N}";

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(queue, exchange, routingKey: string.Empty);

        return (channel, queue);
    }
}
