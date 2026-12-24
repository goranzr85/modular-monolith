using Modular.Common.Events;

namespace Modular.Payments.Models.DomainEvents;

public sealed record PaymentPaidEvent(Guid OrderId, Guid PaymentId) : IDomainEvent;
