using Marten;
using Modular.Common;
using Modular.Orders.Infrastructure.BackgroundJobs;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Cancel;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Orders.UseCases.Orders.PaymentSucceeded;
using Modular.Payments.IntegrationEvents;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrdersCollection))]
public sealed class PaymentSucceededTests
{
    private readonly OrdersFixture _orders;

    public PaymentSucceededTests(OrdersFixture orders)
    {
        _orders = orders;
    }

    [Fact]
    public async Task ReservedStock_RequestsThePayment()
    {
        var receive = await _orders.ListenAsync<RequestPayment>();
        OrderView order = await _orders.PlaceAsync();

        await _orders.ReserveAsync(order.Id);

        var published = await receive(message => message.OrderId == order.Id);
        Assert.Equal(new RequestPayment(order.Id, order.CustomerId, 20m), published?.Message);
        Assert.Equal((await _orders.EventsAsync(order.Id))[^1].Id.ToString(), published?.MessageId);
    }

    [Fact]
    public async Task ASuccessfulPayment_MakesTheOrderPaidOnce_AndIsNotAFailedEvent()
    {
        OrderView order = await _orders.PlaceAsync();
        await _orders.ReserveAsync(order.Id);
        var receive = await _orders.ListenAsync<OrderCanceledIntegrationEvent>();
        Guid paymentId = Guid.NewGuid();

        await PayAsync(order.Id, paymentId);
        await PayAsync(order.Id, paymentId);

        OrderView paid = (await _orders.FindAsync(order.Id))!;
        JasperFx.Events.IEvent[] events = await _orders.EventsAsync(order.Id);
        Assert.Equal(OrderState.Paid, paid.State);
        Assert.NotNull(paid.PaidAt);
        Assert.Equal(paymentId, Assert.IsType<OrderPaid>(events[^1].Data).PaymentId);
        Assert.Equal(3, events.Length);

        await CancelAsync(order.Id, CancellationReason.CanceledByOperator);
        Assert.True((await receive(message => message.OrderId == order.Id))?.Message.WasPaid);
        await using IQuerySession session = _orders.Store.QuerySession();
        Assert.Null(await session.LoadAsync<UnpublishedEvent>(events[^1].Id));
    }

    [Fact]
    public async Task APaymentOfACanceledOrder_IsIgnored_AndOneOfAnUnknownOrderIsAnError()
    {
        OrderView order = await _orders.PlaceAsync();
        await _orders.ReserveAsync(order.Id);
        await CancelAsync(order.Id, CancellationReason.CanceledByCustomer);

        await PayAsync(order.Id, Guid.NewGuid());

        Assert.Equal(OrderState.Canceled, (await _orders.FindAsync(order.Id))!.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => PayAsync(Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task APaymentThatMeetsTheDeadline_LeavesTheOrderEitherPaidOrExpired()
    {
        for (int round = 0; round < 5; round++)
        {
            OrderView order = await _orders.PlaceAsync();
            await _orders.ReserveAsync(order.Id);
            _orders.Clock.Advance(TimeSpan.FromMinutes(31));

            await Task.WhenAll(PayAsync(order.Id, Guid.NewGuid()),
                _orders.RunAsync<CheckWaitingOrdersJob>(job => job.CheckAsync(CancellationToken.None)));

            OrderView ended = (await _orders.FindAsync(order.Id))!;
            Assert.True(ended.State is OrderState.Paid || ended.CancellationReason is CancellationReason.PaymentExpired);
            Assert.Equal(3, (await _orders.EventsAsync(order.Id)).Length);
        }
    }

    private Task PayAsync(Guid orderId, Guid paymentId) => _orders.RunAsync<PaymentSucceededHandler>(handler =>
        handler.ConsumeAsync(new PaymentSucceededIntegrationEvent(orderId, paymentId), CancellationToken.None));

    private async Task CancelAsync(Guid orderId, CancellationReason reason)
    {
        var result = await _orders.RunAsync<CancelOrderCommandHandler, ErrorOr.ErrorOr<Unit>>(handler =>
            handler.Handle(new CancelOrderCommand(orderId, reason), CancellationToken.None));

        Assert.False(result.IsError);
    }
}
