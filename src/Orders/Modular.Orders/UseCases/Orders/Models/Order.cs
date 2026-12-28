using ErrorOr;
using Modular.Orders.Errors;
using Modular.Orders.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.Models;

public sealed class Order
{
    public static readonly TimeSpan TimeToPay = TimeSpan.FromMinutes(30);

    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public OrderState State { get; set; }
    public OrderItem[] Items { get; set; } = [];
    public string Recipient { get; set; } = string.Empty;
    public ShippingAddress? ShippingAddress { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset? PaymentDeadline { get; set; }
    public bool WasPaid { get; set; }

    public ErrorOr<OrderStockReserved> ReserveStock(DateTimeOffset now) => State is OrderState.Placed
        ? new OrderStockReserved(Id, now + TimeToPay, now)
        : OrderErrors.NotAllowed(Id, State);

    public ErrorOr<OrderPaid> Pay(Guid paymentId, DateTimeOffset now) => State is OrderState.AwaitingPayment
        ? new OrderPaid(Id, paymentId, now)
        : OrderErrors.NotAllowed(Id, State);

    public ErrorOr<OrderShipped> Ship(string shippedBy, DateTimeOffset now) => State is OrderState.Paid
        ? new OrderShipped(Id, shippedBy, now)
        : OrderErrors.NotAllowed(Id, State);

    public ErrorOr<OrderCanceled> Cancel(CancellationReason reason, string[] missingSkus, DateTimeOffset now)
    {
        bool isAllowed = reason switch
        {
            CancellationReason.OutOfStock => State is OrderState.Placed,
            CancellationReason.PaymentExpired => State is OrderState.AwaitingPayment && PaymentDeadline <= now,
            _ => State is OrderState.Placed or OrderState.AwaitingPayment or OrderState.Paid
        };

        return isAllowed ? new OrderCanceled(Id, reason, missingSkus, now) : OrderErrors.NotAllowed(Id, State);
    }

    public void Apply(OrderPlaced placed)
    {
        Id = placed.OrderId;
        CustomerId = placed.CustomerId;
        Items = placed.Items;
        Recipient = placed.Recipient;
        ShippingAddress = placed.ShippingAddress;
        Total = placed.Total;
        State = OrderState.Placed;
    }

    public void Apply(OrderStockReserved reserved)
    {
        PaymentDeadline = reserved.PaymentDeadline;
        State = OrderState.AwaitingPayment;
    }

    public void Apply(OrderPaid paid)
    {
        WasPaid = true;
        State = OrderState.Paid;
    }

    public void Apply(OrderShipped shipped) => State = OrderState.Shipped;

    public void Apply(OrderCanceled canceled) => State = OrderState.Canceled;
}
