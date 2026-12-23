using Modular.Common.Events;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerChangedShippingAddressEvent(Guid CustomerId, string Street, string City, string State, string Zip) : IDomainEvent;
