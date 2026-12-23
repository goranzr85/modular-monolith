using Modular.Common.Events;
using Modular.Common.User;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerCreatedEvent(Guid Id, string FirstName, string? MiddleName, string LastName,
    string Street, string City, string State, string Zip,
    string? Email, string? PhoneNumber, PrimaryContactType PrimaryContactType) : IDomainEvent;
