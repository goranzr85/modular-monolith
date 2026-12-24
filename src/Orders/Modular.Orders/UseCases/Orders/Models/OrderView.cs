using Modular.Orders.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.Models;

public sealed class OrderView
{
    public Guid Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public OrderState State { get; set; }
    public CancellationReason? CancellationReason { get; set; }
    public string[] MissingSkus { get; set; } = [];
    public OrderItem[] Items { get; set; } = [];
    public string Recipient { get; set; } = string.Empty;
    public ShippingAddress? ShippingAddress { get; set; }
    public decimal Total { get; set; }
    public DateTimeOffset PlacedAt { get; set; }
    public DateTimeOffset? PaymentDeadline { get; set; }
    public DateTimeOffset? StockReservedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? ShippedAt { get; set; }
    public DateTimeOffset? CanceledAt { get; set; }

    public void Apply(OrderPlaced placed)
    {
        Id = placed.OrderId;
        Number = placed.OrderId.ToString()[..8];
        CustomerId = placed.CustomerId;
        Items = placed.Items;
        Recipient = placed.Recipient;
        ShippingAddress = placed.ShippingAddress;
        Total = placed.Total;
        PlacedAt = placed.OccurredAt;
        State = OrderState.Placed;
    }

    public void Apply(OrderStockReserved reserved)
    {
        PaymentDeadline = reserved.PaymentDeadline;
        StockReservedAt = reserved.OccurredAt;
        State = OrderState.AwaitingPayment;
    }

    public void Apply(OrderPaid paid)
    {
        PaidAt = paid.OccurredAt;
        State = OrderState.Paid;
    }

    public void Apply(OrderShipped shipped)
    {
        ShippedAt = shipped.OccurredAt;
        State = OrderState.Shipped;
    }

    public void Apply(OrderCanceled canceled)
    {
        CancellationReason = canceled.Reason;
        MissingSkus = canceled.MissingSkus;
        CanceledAt = canceled.OccurredAt;
        State = OrderState.Canceled;
    }
}
