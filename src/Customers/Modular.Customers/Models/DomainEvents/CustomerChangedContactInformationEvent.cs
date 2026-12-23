using Modular.Common.Events;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerChangedContactInformationEvent(CustomerState Customer) : IDomainEvent;
