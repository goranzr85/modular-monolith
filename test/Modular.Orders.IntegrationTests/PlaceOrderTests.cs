using ErrorOr;
using Modular.Orders.Errors;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Common;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Orders.UseCases.Orders.Place;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrdersCollection))]
public sealed class PlaceOrderTests
{
    private readonly OrdersFixture _orders;

    public PlaceOrderTests(OrdersFixture orders)
    {
        _orders = orders;
    }

    [Fact]
    public async Task AnOrder_IsPlacedWithTheTotalOfAllPieces_AndItsStockIsRequestedOnce()
    {
        string mat = await _orders.AddProductAsync(10.25m, "Desk mat");
        string lamp = await _orders.AddProductAsync(30m, "Lamp");
        Guid orderId = Guid.NewGuid();
        Guid customerId = Guid.NewGuid();
        var receive = await _orders.ListenAsync<ReserveStock>();

        ErrorOr<PlacedOrder> placed = await PlaceAsync(OrdersFixture.Command(orderId, customerId,
            new PlaceOrderItem(mat, 3, 10.25m), new PlaceOrderItem(lamp, 1, 30m)));

        Assert.True(placed.Value.IsNew);
        OrderView order = (await _orders.FindAsync(orderId))!;
        Assert.Equal((orderId.ToString()[..8], customerId, OrderState.Placed, 60.75m), (order.Number, order.CustomerId, order.State, order.Total));
        Assert.Equal([new OrderItem(mat, "Desk mat", 10.25m, 3), new OrderItem(lamp, "Lamp", 30m, 1)], order.Items);
        Assert.Equal(("Ana Doe", OrdersFixture.Address), (order.Recipient, order.ShippingAddress));

        Received<ReserveStock>? request = await receive(message => message.OrderId == orderId);
        Assert.NotNull(request);
        Assert.Equal([new ReserveStockItem(mat, 3), new ReserveStockItem(lamp, 1)], request.Message.Items);
        Assert.Equal(Assert.Single(await _orders.EventsAsync(orderId)).Id.ToString(), request.MessageId);
    }

    [Fact]
    public async Task TheSameOrderIdSentAtTheSameTime_GivesOneOrder()
    {
        string sku = await _orders.AddProductAsync(10m);

        for (int round = 0; round < 10; round++)
        {
            PlaceOrderCommand command = OrdersFixture.Command(Guid.NewGuid(), Guid.NewGuid(), new PlaceOrderItem(sku, 1, 10m));

            ErrorOr<PlacedOrder>[] results = await Task.WhenAll(PlaceAsync(command), PlaceAsync(command));

            Assert.All(results, result => Assert.Equal(command.OrderId, result.Value.Order.Id));
            Assert.Single(results, result => result.Value.IsNew);
            Assert.Single(await _orders.EventsAsync(command.OrderId));
        }
    }

    [Fact]
    public async Task ARepeatedOrder_IsReturnedAlsoWhenThePriceHasChangedSince()
    {
        string sku = await _orders.AddProductAsync(10m);
        PlaceOrderCommand command = OrdersFixture.Command(Guid.NewGuid(), Guid.NewGuid(), new PlaceOrderItem(sku, 1, 10m));
        await PlaceAsync(command);
        await _orders.ChangeProductAsync(sku, "Desk mat", 12m, 2);

        ErrorOr<PlacedOrder> repeated = await PlaceAsync(command);

        Assert.False(repeated.Value.IsNew);
        Assert.Equal(10m, repeated.Value.Order.Total);
    }

    [Fact]
    public async Task AnOrderIdOfSomeoneElse_IsRefusedWithoutDetails()
    {
        OrderView existing = await _orders.PlaceAsync();
        string sku = await _orders.AddProductAsync(10m);

        ErrorOr<PlacedOrder> refused = await PlaceAsync(OrdersFixture.Command(existing.Id, Guid.NewGuid(), new PlaceOrderItem(sku, 1, 10m)));

        Assert.Equal(ErrorType.Conflict, refused.FirstError.Type);
        Assert.Equal("Order.IdIsTaken", refused.FirstError.Code);
        Assert.Null(refused.FirstError.Metadata);
    }

    [Fact]
    public async Task AChangedPrice_PlacesNothing_AndGivesTheCurrentPrices()
    {
        string changed = await _orders.AddProductAsync(10m);
        string unchanged = await _orders.AddProductAsync(5m);
        await _orders.ChangeProductAsync(changed, "Desk mat", 12.5m, 2);
        Guid orderId = Guid.NewGuid();

        ErrorOr<PlacedOrder> refused = await PlaceAsync(OrdersFixture.Command(orderId, Guid.NewGuid(),
            new PlaceOrderItem(changed, 1, 10m), new PlaceOrderItem(unchanged, 1, 5m)));

        Assert.Equal("Order.PricesChanged", refused.FirstError.Code);
        Assert.Equal(ErrorType.Conflict, refused.FirstError.Type);
        Assert.Equal([new CurrentPrice(changed, 12.5m), new CurrentPrice(unchanged, 5m)], (CurrentPrice[])refused.FirstError.Metadata!["prices"]);
        Assert.Null(await _orders.FindAsync(orderId));
    }

    [Fact]
    public async Task AnUnknownProduct_PlacesNothing_AndIsNamed()
    {
        string sku = await _orders.AddProductAsync(10m);
        Guid orderId = Guid.NewGuid();

        ErrorOr<PlacedOrder> refused = await PlaceAsync(OrdersFixture.Command(orderId, Guid.NewGuid(),
            new PlaceOrderItem(sku, 1, 10m), new PlaceOrderItem("NOPE-01", 1, 10m)));

        Assert.Equal(ErrorType.Conflict, refused.FirstError.Type);
        Assert.Equal(["NOPE-01"], (string[])refused.FirstError.Metadata!["unknownSkus"]);
        Assert.Null(await _orders.FindAsync(orderId));
    }

    [Theory]
    [InlineData(1, 0.49, false)]
    [InlineData(1, 0.50, true)]
    [InlineData(1, 999_999.99, true)]
    [InlineData(2, 500_000, false)]
    [InlineData(0, 10, false)]
    [InlineData(99, 10, true)]
    [InlineData(100, 10, false)]
    public async Task QuantitiesAndTotals_HaveLimits(int quantity, double price, bool isAccepted)
    {
        string sku = await _orders.AddProductAsync((decimal)price);

        ErrorOr<PlacedOrder> result = await PlaceAsync(OrdersFixture.Command(Guid.NewGuid(), Guid.NewGuid(),
            new PlaceOrderItem(sku, quantity, (decimal)price)));

        Assert.Equal(isAccepted, !result.IsError);

        if (!isAccepted)
        {
            Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        }
    }

    [Fact]
    public async Task AnIncompleteOrder_IsRefused()
    {
        PlaceOrderItem item = new("MAT-01", 1, 10m);
        PlaceOrderCommand valid = OrdersFixture.Command(Guid.NewGuid(), Guid.NewGuid(), item);
        PlaceOrderCommand[] invalid =
        [
            valid with { OrderId = Guid.Empty },
            valid with { Items = null },
            valid with { Items = [] },
            valid with { Items = [item, item] },
            valid with { Items = [null!] },
            valid with { Items = [item with { Sku = " " }] },
            valid with { Items = Enumerable.Range(1, 51).Select(number => item with { Sku = $"MAT-{number}" }).ToArray() },
            valid with { Recipient = " " },
            valid with { ShippingAddress = null },
            valid with { ShippingAddress = OrdersFixture.Address with { Zip = "" } }
        ];

        foreach (PlaceOrderCommand command in invalid)
        {
            ErrorOr<PlacedOrder> result = await PlaceAsync(command);

            Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        }
    }

    [Fact]
    public async Task TheProductCopy_IsCreatedUpdatedAndIgnoresOlderVersions()
    {
        string sku = await _orders.AddProductAsync(10m, "First");
        await _orders.ChangeProductAsync(sku, "Third", 30m, 3);
        await _orders.ChangeProductAsync(sku, "Second", 20m, 2);
        await _orders.ChangeProductAsync(sku, "Repeated", 31m, 3);

        await using var session = _orders.Store.QuerySession();
        Product product = (await session.LoadAsync<Product>(sku))!;

        Assert.Equal(("Third", 30m, 3L), (product.Name, product.Price, product.Version));
    }

    private Task<ErrorOr<PlacedOrder>> PlaceAsync(PlaceOrderCommand command) =>
        _orders.RunAsync<PlaceOrderCommandHandler, ErrorOr<PlacedOrder>>(handler => handler.Handle(command, CancellationToken.None));
}
