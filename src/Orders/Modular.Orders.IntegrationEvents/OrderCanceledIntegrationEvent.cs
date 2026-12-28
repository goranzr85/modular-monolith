using System.Text.Json.Serialization;
using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;

public sealed record OrderCanceledIntegrationEvent(
    Guid OrderId,
    Guid CustomerId,
    CancellationReason Reason,
    string[] MissingSkus,
    bool WasPaid,
    OrderedItem[] Items,
    decimal Total) : IIntegrationEvent, IOrderMessage;

public sealed record OrderedItem(string Sku, string Name, decimal Price, uint Quantity);

[JsonConverter(typeof(JsonStringEnumConverter<CancellationReason>))]
public enum CancellationReason
{
    OutOfStock,
    PaymentExpired,
    CanceledByCustomer,
    CanceledByOperator
}
