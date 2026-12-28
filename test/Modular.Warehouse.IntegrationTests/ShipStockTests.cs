using Marten;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Orders.IntegrationEvents;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Reservations.Ship;
using Xunit;

namespace Modular.Warehouse.IntegrationTests;

public sealed class ShipStockTests : IClassFixture<ReservationFixture>
{
    private readonly ReservationFixture _warehouse;

    public ShipStockTests(ReservationFixture warehouse)
    {
        _warehouse = warehouse;
    }

    [Fact]
    public async Task AShipment_LowersOnHandAndReservedOnce_AlsoWhenTheMessageArrivesTwice()
    {
        string first = await _warehouse.SeedAsync(8);
        string second = await _warehouse.SeedAsync(2);
        Guid orderId = Guid.NewGuid();
        await _warehouse.ReserveAsync(orderId, (first, 3), (second, 2));
        await _warehouse.ReserveAsync(Guid.NewGuid(), (first, 1));

        await ShipAsync(orderId);
        await ShipAsync(orderId);

        await AssertStockAsync(first, onHand: 5, reserved: 1);
        await AssertStockAsync(second, onHand: 0, reserved: 0);
        Assert.IsType<ReservationClosed>((await _warehouse.EventsAsync(orderId))[^1]);
        Assert.Equal(2, (await _warehouse.EventsAsync(orderId)).Length);
    }

    [Fact]
    public async Task APublishedShipment_ReachesTheWarehouse_AndItsEventsAreNotRecordedAsFailed()
    {
        string sku = await _warehouse.SeedAsync(4);
        Guid orderId = Guid.NewGuid();
        await _warehouse.ReserveAsync(orderId, (sku, 4));

        await _warehouse.Publisher.PublishAsync(Shipment(orderId));

        Product? shipped = await Eventually.WaitForAsync(async () =>
            await _warehouse.LoadAsync(sku) is { Quantity: 0 } product ? product : null, TimeSpan.FromSeconds(30));
        Assert.NotNull(shipped);
        await Task.Delay(TimeSpan.FromSeconds(2));
        await using IQuerySession session = _warehouse.Store.QuerySession();
        Assert.Empty(await session.Query<UnpublishedEvent>().Where(e => e.EventType == nameof(ReservedProductShipped)).ToListAsync());
    }

    [Fact]
    public async Task AShipmentWithoutReservedStock_IsAnError()
    {
        string sku = await _warehouse.SeedAsync(1);
        Guid rejected = Guid.NewGuid();
        await _warehouse.ReserveAsync(rejected, (sku, 2));

        await Assert.ThrowsAsync<InvalidOperationException>(() => ShipAsync(rejected));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ShipAsync(Guid.NewGuid()));

        await AssertStockAsync(sku, onHand: 1, reserved: 0);
    }

    private async Task ShipAsync(Guid orderId)
    {
        await using AsyncServiceScope scope = _warehouse.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ShipStockHandler>().ConsumeAsync(Shipment(orderId), CancellationToken.None);
    }

    private static OrderShippedIntegrationEvent Shipment(Guid orderId) => new()
    {
        OrderId = orderId,
        CustomerId = Guid.NewGuid(),
        ShippedDate = DateOnly.FromDateTime(DateTime.UtcNow),
        Products = [],
        TotalAmounts = new Price(0m)
    };

    private async Task AssertStockAsync(string sku, uint onHand, uint reserved)
    {
        Product product = await _warehouse.LoadAsync(sku);

        Assert.Equal((onHand, reserved), (product.Quantity, product.Reserved));
    }
}
