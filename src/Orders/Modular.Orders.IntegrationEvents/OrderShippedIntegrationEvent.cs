using Modular.Common;
using Modular.Common.Events;

namespace Modular.Orders.IntegrationEvents;
public sealed class OrderShippedIntegrationEvent : IIntegrationEvent, IOrderMessage
{
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public DateOnly ShippedDate { get; set; }
    public (string ProductName, uint Quantity, Price Price)[] Products { get; set; }
    public Price TotalAmounts { get; set; }
    public string? Recipient { get; set; }
    public ShippedTo? ShippingAddress { get; set; }
}

public sealed record ShippedTo(string Street, string City, string State, string Zip);
