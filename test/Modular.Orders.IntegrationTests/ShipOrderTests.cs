using ErrorOr;
using Marten;
using Modular.Common;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Cancel;
using Modular.Orders.UseCases.Orders.List;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Orders.UseCases.Orders.PaymentSucceeded;
using Modular.Orders.UseCases.Orders.Ship;
using Modular.Payments.IntegrationEvents;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrdersCollection))]
public sealed class ShipOrderTests
{
    private readonly OrdersFixture _orders;

    public ShipOrderTests(OrdersFixture orders)
    {
        _orders = orders;
    }

    [Fact]
    public async Task APaidOrder_IsShippedOnce_AndTheMessageCarriesWhatTheEmailNeeds()
    {
        OrderView order = await PaidOrderAsync();
        var receive = await _orders.ListenAsync<OrderShippedIntegrationEvent>();

        ErrorOr<Unit> shipped = await ShipAsync(order.Id);
        ErrorOr<Unit> repeated = await ShipAsync(order.Id);

        OrderView view = (await _orders.FindAsync(order.Id))!;
        JasperFx.Events.IEvent[] events = await _orders.EventsAsync(order.Id);
        var published = await receive(message => message.OrderId == order.Id);
        Assert.False(shipped.IsError);
        Assert.Equal(ErrorType.Conflict, repeated.FirstError.Type);
        Assert.Equal(OrderState.Shipped, view.State);
        Assert.NotNull(view.ShippedAt);
        Assert.Equal("operator-1", Assert.IsType<OrderShipped>(events[^1].Data).Operator);
        Assert.Equal(4, events.Length);
        Assert.NotNull(published);
        Assert.Equal(events[^1].Id.ToString(), published.MessageId);
        Assert.Equal((order.CustomerId, 20m, "Ana Doe"),
            (published.Message.CustomerId, published.Message.TotalAmounts.Value, published.Message.Recipient));
        Assert.Equal(new ShippedTo("123 Main St", "Springfield", "IL", "62704"), published.Message.ShippingAddress);
        Assert.Equal([("Desk mat", 2u, new Price(10m))], published.Message.Products);
        await using IQuerySession session = _orders.Store.QuerySession();
        Assert.Null(await session.LoadAsync<UnpublishedEvent>(events[^1].Id));
    }

    [Fact]
    public async Task AnUnpaidOrder_CannotBeShipped_AndAnUnknownOneIsNotFound()
    {
        OrderView order = await _orders.PlaceAsync();
        await _orders.ReserveAsync(order.Id);

        Assert.Equal(ErrorType.Conflict, (await ShipAsync(order.Id)).FirstError.Type);
        Assert.Equal(ErrorType.NotFound, (await ShipAsync(Guid.NewGuid())).FirstError.Type);
        Assert.Equal(OrderState.AwaitingPayment, (await _orders.FindAsync(order.Id))!.State);
    }

    [Fact]
    public async Task ACancellationAndAShipmentAtTheSameTime_OneWinsAndTheOtherIsAConflict()
    {
        for (int round = 0; round < 10; round++)
        {
            OrderView order = await PaidOrderAsync();

            ErrorOr<Unit>[] results = await Task.WhenAll(ShipAsync(order.Id), CancelAsync(order.Id));

            ErrorOr<Unit> refused = Assert.Single(results, result => result.IsError);
            OrderState expected = results[0].IsError ? OrderState.Canceled : OrderState.Shipped;
            Assert.Equal(ErrorType.Conflict, refused.FirstError.Type);
            Assert.Equal(expected, (await _orders.FindAsync(order.Id))!.State);
            Assert.Equal(4, (await _orders.EventsAsync(order.Id)).Length);
        }
    }

    [Fact]
    public async Task PaidOrders_AreListedOldestFirst_AndTheOthersNewestFirst()
    {
        Guid customerId = Guid.NewGuid();
        OrderView first = await PaidOrderAsync(customerId);
        OrderView second = await PaidOrderAsync(customerId);

        Assert.Equal([first.Id, second.Id], await IdsAsync(OrderState.Paid));
        Assert.Equal([second.Id, first.Id], await IdsAsync(null));

        async Task<Guid[]> IdsAsync(OrderState? state)
        {
            ErrorOr<PagedResult<OrderListItem>> page = await _orders.RunAsync<ListOrdersQueryHandler, ErrorOr<PagedResult<OrderListItem>>>(
                handler => handler.Handle(new ListOrdersQuery(null, null, State: state, CustomerId: customerId), CancellationToken.None));

            return page.Value.Items.Select(order => order.Id).ToArray();
        }
    }

    private async Task<OrderView> PaidOrderAsync(Guid? customerId = null)
    {
        OrderView order = await _orders.PlaceAsync(customerId);
        await _orders.ReserveAsync(order.Id);
        await _orders.RunAsync<PaymentSucceededHandler>(handler =>
            handler.ConsumeAsync(new PaymentSucceededIntegrationEvent(order.Id, Guid.NewGuid()), CancellationToken.None));

        return order;
    }

    private Task<ErrorOr<Unit>> ShipAsync(Guid orderId) => _orders.RunAsync<ShipOrderCommandHandler, ErrorOr<Unit>>(handler =>
        handler.Handle(new ShipOrderCommand(orderId, "operator-1"), CancellationToken.None));

    private Task<ErrorOr<Unit>> CancelAsync(Guid orderId) => _orders.RunAsync<CancelOrderCommandHandler, ErrorOr<Unit>>(handler =>
        handler.Handle(new CancelOrderCommand(orderId, CancellationReason.CanceledByCustomer), CancellationToken.None));
}
