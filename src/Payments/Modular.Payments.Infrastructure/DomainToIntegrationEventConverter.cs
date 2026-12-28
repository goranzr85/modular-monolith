using Modular.Common.Events;
using Modular.Payments.IntegrationEvents;
using Modular.Payments.Models.DomainEvents;

namespace Modular.Payments.Infrastructure;

internal static class DomainToIntegrationEventConverter
{
    internal static IIntegrationEvent Convert(IDomainEvent domainEvent) => domainEvent switch
    {
        PaymentPaidEvent paid => new PaymentSucceededIntegrationEvent(paid.OrderId, paid.PaymentId),
        PaymentRefundedEvent refunded => new PaymentRefundedIntegrationEvent(refunded.OrderId, refunded.CustomerId, refunded.Amount),
        _ => throw new InvalidOperationException($"Unknown domain event type: {domainEvent.GetType().Name}")
    };
}
