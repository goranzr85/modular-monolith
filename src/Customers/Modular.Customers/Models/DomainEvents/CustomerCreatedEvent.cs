using Modular.Common.Events;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerCreatedEvent(CustomerState Customer) : IDomainEvent;
