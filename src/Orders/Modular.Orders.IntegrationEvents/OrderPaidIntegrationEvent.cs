using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;

public sealed record OrderPaidIntegrationEvent(
    Guid OrderId,
    Guid CustomerId,
    OrderedItem[] Items,
    decimal Total,
    string Recipient,
    ShippedTo? ShippingAddress) : IIntegrationEvent, IOrderMessage;
