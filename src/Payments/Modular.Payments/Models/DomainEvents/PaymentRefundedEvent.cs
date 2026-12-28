using Modular.Common.Events;

namespace Modular.Payments.Models.DomainEvents;

public sealed record PaymentRefundedEvent(Guid OrderId, Guid CustomerId, decimal Amount) : IDomainEvent;
