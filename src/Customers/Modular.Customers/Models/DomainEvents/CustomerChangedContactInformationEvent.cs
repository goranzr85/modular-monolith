using Modular.Common.Events;
using Modular.Common.User;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerChangedContactInformationEvent(Guid CustomerId, string? Email, string? PhoneNumber, PrimaryContactType PrimaryContactType) : IDomainEvent;
