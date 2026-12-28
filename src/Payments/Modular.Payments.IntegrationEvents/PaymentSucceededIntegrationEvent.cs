using Modular.Common.Events;

namespace Modular.Payments.IntegrationEvents;

public sealed record PaymentSucceededIntegrationEvent(Guid OrderId, Guid PaymentId) : IIntegrationEvent, IOrderMessage;
