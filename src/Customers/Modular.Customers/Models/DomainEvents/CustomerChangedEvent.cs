using Modular.Common.Events;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerChangedEvent(CustomerState Customer) : IDomainEvent;
