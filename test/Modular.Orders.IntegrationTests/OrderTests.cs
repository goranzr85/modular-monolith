using ErrorOr;
using Modular.Orders.IntegrationEvents;
using Modular.Orders.UseCases.Orders.Models;
using Xunit;

namespace Modular.Orders.IntegrationTests;

public sealed class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(OrderState.Placed, "reserve,cancel,outOfStock")]
    [InlineData(OrderState.AwaitingPayment, "pay,cancel,expire")]
    [InlineData(OrderState.Paid, "ship,cancel")]
    [InlineData(OrderState.Shipped, "")]
    [InlineData(OrderState.Canceled, "")]
    public void EachState_AllowsOnlyItsOwnChanges(OrderState state, string allowed)
    {
        Order order = new() { Id = Guid.NewGuid(), State = state, PaymentDeadline = Now };

        (string Name, bool IsAllowed)[] changes =
        [
            ("reserve", !order.ReserveStock(Now).IsError),
            ("pay", !order.Pay(Guid.NewGuid(), Now).IsError),
            ("ship", !order.Ship("operator", Now).IsError),
            ("cancel", !order.Cancel(CancellationReason.CanceledByCustomer, [], Now).IsError),
            ("outOfStock", !order.Cancel(CancellationReason.OutOfStock, ["MAT-01"], Now).IsError),
            ("expire", !order.Cancel(CancellationReason.PaymentExpired, [], Now).IsError)
        ];

        Assert.Equal(allowed, string.Join(',', changes.Where(change => change.IsAllowed).Select(change => change.Name)));
    }

    [Fact]
    public void ADecision_DoesNotChangeTheState_AndARefusalIsAConflict()
    {
        Order order = new() { Id = Guid.NewGuid(), State = OrderState.Placed };

        ErrorOr<OrderStockReserved> reserved = order.ReserveStock(Now);

        Assert.Equal(OrderState.Placed, order.State);
        Assert.Equal(Now.AddMinutes(30), reserved.Value.PaymentDeadline);
        Assert.Equal(ErrorType.Conflict, order.Ship("operator", Now).FirstError.Type);
    }

    [Fact]
    public void AnOrder_DoesNotExpireBeforeItsDeadline()
    {
        Order order = new() { Id = Guid.NewGuid(), State = OrderState.AwaitingPayment, PaymentDeadline = Now };

        Assert.True(order.Cancel(CancellationReason.PaymentExpired, [], Now.AddTicks(-1)).IsError);
        Assert.False(order.Cancel(CancellationReason.PaymentExpired, [], Now).IsError);
    }
}
