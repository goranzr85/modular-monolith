using System.Diagnostics.Metrics;
using ErrorOr;
using Modular.Common;
using Modular.Orders.Infrastructure.BackgroundJobs;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Cancel;
using Modular.Orders.UseCases.Orders.Models;
using Xunit;

namespace Modular.Orders.IntegrationTests;

[Collection(nameof(OrdersCollection))]
public sealed class OrderLifecycleTests
{
    private readonly OrdersFixture _orders;

    public OrderLifecycleTests(OrdersFixture orders)
    {
        _orders = orders;
    }

    [Fact]
    public async Task ReservedStock_StartsTheDeadlineOnce()
    {
        OrderView order = await _orders.PlaceAsync();

        await _orders.ReserveAsync(order.Id);
        OrderView first = (await _orders.FindAsync(order.Id))!;
        await _orders.ReserveAsync(order.Id);
        OrderView second = (await _orders.FindAsync(order.Id))!;

        Assert.Equal(OrderState.AwaitingPayment, first.State);
        Assert.Equal(first.StockReservedAt + TimeSpan.FromMinutes(30), first.PaymentDeadline);
        Assert.Equal(first.PaymentDeadline, second.PaymentDeadline);
        Assert.Equal(2, (await _orders.EventsAsync(order.Id)).Length);
    }

    [Fact]
    public async Task RejectedStock_CancelsTheOrder_AndSaysWhatIsMissing()
    {
        OrderView order = await _orders.PlaceAsync();
        string sku = order.Items[0].Sku;
        var receive = await _orders.ListenAsync<OrderCanceledIntegrationEvent>();

        await _orders.RejectAsync(order.Id, sku);
        await _orders.ReserveAsync(order.Id);

        OrderView canceled = (await _orders.FindAsync(order.Id))!;
        Assert.Equal((OrderState.Canceled, CancellationReason.OutOfStock), (canceled.State, canceled.CancellationReason));
        Assert.Equal([sku], canceled.MissingSkus);
        var published = await receive(message => message.OrderId == order.Id);
        Assert.NotNull(published);
        Assert.Equal((order.CustomerId, CancellationReason.OutOfStock, false, 20m),
            (published.Message.CustomerId, published.Message.Reason, published.Message.WasPaid, published.Message.Total));
        Assert.Equal([sku], published.Message.MissingSkus);
        Assert.Equal([new OrderedItem(sku, "Desk mat", 10m, 2)], published.Message.Items);
        Assert.Equal((await _orders.EventsAsync(order.Id))[^1].Id.ToString(), published.MessageId);
    }

    [Fact]
    public async Task AnAnswerAboutAnUnknownOrder_IsAnError()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _orders.ReserveAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _orders.RejectAsync(Guid.NewGuid(), "MAT-01"));
    }

    [Fact]
    public async Task AnUnpaidOrder_ExpiresAfterItsDeadline_AndNotBefore()
    {
        OrderView order = await _orders.PlaceAsync();
        await _orders.ReserveAsync(order.Id);
        var receive = await _orders.ListenAsync<OrderCanceledIntegrationEvent>();

        _orders.Clock.Advance(TimeSpan.FromMinutes(29));
        await CheckWaitingOrdersAsync();
        OrderState before = (await _orders.FindAsync(order.Id))!.State;
        _orders.Clock.Advance(TimeSpan.FromMinutes(2));
        await CheckWaitingOrdersAsync();
        await CheckWaitingOrdersAsync();

        OrderView after = (await _orders.FindAsync(order.Id))!;
        Assert.Equal(OrderState.AwaitingPayment, before);
        Assert.Equal((OrderState.Canceled, CancellationReason.PaymentExpired), (after.State, after.CancellationReason));
        Assert.Equal(3, (await _orders.EventsAsync(order.Id)).Length);
        Assert.NotNull(await receive(message => message.OrderId == order.Id && message.Reason == CancellationReason.PaymentExpired));
    }

    [Fact]
    public async Task AnOrderThatWaitsTooLongForItsStock_IsCountedButNotCanceled()
    {
        long counted = 0;
        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, meters) =>
        {
            if (instrument.Name == "orders.stuck_in_placed")
            {
                meters.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, count, _, _) => Interlocked.Add(ref counted, count));
        listener.Start();
        OrderView order = await _orders.PlaceAsync();

        _orders.Clock.Advance(TimeSpan.FromMinutes(6));
        await CheckWaitingOrdersAsync();

        Assert.True(Interlocked.Read(ref counted) >= 1);
        Assert.Equal(OrderState.Placed, (await _orders.FindAsync(order.Id))!.State);
    }

    [Fact]
    public async Task ACancellation_IsAcceptedOnlyFromTheOwnerOrAnOperator()
    {
        OrderView own = await _orders.PlaceAsync();
        OrderView other = await _orders.PlaceAsync();

        ErrorOr<Unit> foreign = await CancelAsync(own.Id, CancellationReason.CanceledByCustomer, Guid.NewGuid());
        ErrorOr<Unit> missing = await CancelAsync(Guid.NewGuid(), CancellationReason.CanceledByCustomer, own.CustomerId);
        ErrorOr<Unit> byOwner = await CancelAsync(own.Id, CancellationReason.CanceledByCustomer, own.CustomerId);
        ErrorOr<Unit> repeated = await CancelAsync(own.Id, CancellationReason.CanceledByCustomer, own.CustomerId);
        ErrorOr<Unit> byOperator = await CancelAsync(other.Id, CancellationReason.CanceledByOperator);

        Assert.Equal(ErrorType.NotFound, foreign.FirstError.Type);
        Assert.Equal(missing.FirstError.Code, foreign.FirstError.Code);
        Assert.False(byOwner.IsError);
        Assert.Equal(ErrorType.Conflict, repeated.FirstError.Type);
        Assert.False(byOperator.IsError);
        Assert.Equal(CancellationReason.CanceledByOperator, (await _orders.FindAsync(other.Id))!.CancellationReason);
    }

    [Fact]
    public async Task ACanceledPaidOrder_SaysThatItWasPaid()
    {
        OrderView order = await _orders.PlaceAsync();
        await _orders.ReserveAsync(order.Id);
        await _orders.AppendAsync(order.Id, new OrderPaid(order.Id, Guid.NewGuid(), DateTimeOffset.UtcNow));
        var receive = await _orders.ListenAsync<OrderCanceledIntegrationEvent>();

        await CancelAsync(order.Id, CancellationReason.CanceledByCustomer, order.CustomerId);

        var published = await receive(message => message.OrderId == order.Id);
        Assert.True(published?.Message.WasPaid);
    }

    [Fact]
    public async Task ACancellationAndTheAnswerAboutTheStockAtTheSameTime_AlwaysEndCanceled()
    {
        for (int round = 0; round < 10; round++)
        {
            OrderView order = await _orders.PlaceAsync();

            await Task.WhenAll(_orders.ReserveAsync(order.Id),
                CancelAsync(order.Id, CancellationReason.CanceledByCustomer, order.CustomerId));

            Assert.Equal(OrderState.Canceled, (await _orders.FindAsync(order.Id))!.State);
        }
    }

    private Task<ErrorOr<Unit>> CancelAsync(Guid orderId, CancellationReason reason, Guid? customerId = null) =>
        _orders.RunAsync<CancelOrderCommandHandler, ErrorOr<Unit>>(handler =>
            handler.Handle(new CancelOrderCommand(orderId, reason, customerId), CancellationToken.None));

    private Task CheckWaitingOrdersAsync() => _orders.RunAsync<CheckWaitingOrdersJob>(job => job.CheckAsync(CancellationToken.None));
}
