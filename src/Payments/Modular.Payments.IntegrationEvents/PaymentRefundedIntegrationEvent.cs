using Modular.Common.Events;

namespace Modular.Payments.IntegrationEvents;

public sealed record PaymentRefundedIntegrationEvent(Guid OrderId, Guid CustomerId, decimal Amount) : IIntegrationEvent, IOrderMessage;
