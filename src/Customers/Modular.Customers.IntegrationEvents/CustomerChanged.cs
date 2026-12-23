using Modular.Common.Events;

namespace Modular.Customers.IntegrationEvents;

public sealed record CustomerChanged(Guid CustomerId, long Version, FullName FullName,
    Address ShippingAddress, string Email, string? PhoneNumber) : IIntegrationEvent;
