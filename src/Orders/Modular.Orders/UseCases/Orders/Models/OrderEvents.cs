using Modular.Orders.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.Models;

public sealed record OrderItem(string Sku, string Name, decimal Price, uint Quantity);

public sealed record ShippingAddress(string Street, string City, string State, string Zip);

public sealed record OrderPlaced(Guid OrderId, Guid CustomerId, OrderItem[] Items, string Recipient, ShippingAddress ShippingAddress,
    decimal Total, DateTimeOffset OccurredAt);

public sealed record OrderStockReserved(Guid OrderId, DateTimeOffset PaymentDeadline, DateTimeOffset OccurredAt);

public sealed record OrderPaid(Guid OrderId, Guid PaymentId, DateTimeOffset OccurredAt);

public sealed record OrderShipped(Guid OrderId, string Operator, DateTimeOffset OccurredAt);

public sealed record OrderCanceled(Guid OrderId, CancellationReason Reason, string[] MissingSkus, DateTimeOffset OccurredAt);
