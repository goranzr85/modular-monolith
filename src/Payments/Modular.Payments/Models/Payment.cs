using Modular.Common;
using Modular.Payments.Models.DomainEvents;

namespace Modular.Payments.Models;

public sealed class Payment : AggregateRoot
{
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);

    public Guid Id { get; private init; }
    public Guid OrderId { get; private init; }
    public Guid CustomerId { get; private init; }
    public decimal Amount { get; private init; }
    public DateTimeOffset CreatedAt { get; private init; }
    public PaymentStatus Status { get; private set; }
    public string? GatewayPaymentId { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public RefundStatus? RefundStatus { get; private set; }
    public string? GatewayRefundId { get; private set; }
    public DateTimeOffset? RefundCompletedAt { get; private set; }
    public DateTimeOffset? RefundFailedAt { get; private set; }
    public GatewayCall NextCall { get; private set; }
    public DateTimeOffset? NextCallAt { get; private set; }
    public int FailedCalls { get; private set; }

    private Payment() { }

    internal static Payment Request(Guid orderId, Guid customerId, decimal amount, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        OrderId = orderId,
        CustomerId = customerId,
        Amount = amount,
        CreatedAt = now,
        Status = PaymentStatus.AwaitingPayment
    };

    internal void StartAtGateway(string gatewayPaymentId, DateTimeOffset now)
    {
        if (GatewayPaymentId is not null)
        {
            return;
        }

        GatewayPaymentId = gatewayPaymentId;

        if (Status is PaymentStatus.Canceled)
        {
            Plan(GatewayCall.CancelPayment, now);
        }
    }

    internal void CancelOrder(DateTimeOffset now)
    {
        if (CanceledAt is not null)
        {
            return;
        }

        CanceledAt = now;

        if (Status is PaymentStatus.Paid)
        {
            StartRefund(now);
            return;
        }

        Status = PaymentStatus.Canceled;

        if (GatewayPaymentId is not null)
        {
            Plan(GatewayCall.CancelPayment, now);
        }
    }

    internal void Pay(DateTimeOffset now)
    {
        if (Status is PaymentStatus.Paid)
        {
            return;
        }

        Status = PaymentStatus.Paid;
        PaidAt = now;

        if (CanceledAt is null)
        {
            RaiseEvent(new PaymentPaidEvent(OrderId, Id));
        }
        else
        {
            StartRefund(now);
        }
    }

    internal void AcceptCancellation() => Plan(GatewayCall.None, null);

    internal void AcceptRefund(string gatewayRefundId)
    {
        GatewayRefundId = gatewayRefundId;
        Plan(GatewayCall.None, null);
    }

    internal void CompleteRefund(DateTimeOffset now)
    {
        if (RefundStatus is not Models.RefundStatus.Pending)
        {
            return;
        }

        RefundStatus = Models.RefundStatus.Completed;
        RefundCompletedAt = now;
        Plan(GatewayCall.None, null);
        RaiseEvent(new PaymentRefundedEvent(OrderId, CustomerId, Amount));
    }

    internal void FailRefund(DateTimeOffset now)
    {
        if (RefundStatus is null or Models.RefundStatus.Failed)
        {
            return;
        }

        RefundStatus = Models.RefundStatus.Failed;
        RefundFailedAt = now;
        Plan(GatewayCall.None, null);
    }

    internal void PostponeCall(DateTimeOffset now)
    {
        if (NextCall is GatewayCall.None)
        {
            return;
        }

        double pause = Math.Min(FirstPause.TotalSeconds * Math.Pow(2, FailedCalls), LongestPause.TotalSeconds);
        FailedCalls++;
        NextCallAt = now.AddSeconds(pause);
    }

    private void StartRefund(DateTimeOffset now)
    {
        RefundStatus = Models.RefundStatus.Pending;
        Plan(GatewayCall.Refund, now);
    }

    private void Plan(GatewayCall call, DateTimeOffset? at)
    {
        NextCall = call;
        NextCallAt = at;
        FailedCalls = 0;
    }
}
