using Modular.Common.Events;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerChangedNameEvent(Guid CustomerId, string FirstName, string? MiddleName, string LastName) : IDomainEvent;
