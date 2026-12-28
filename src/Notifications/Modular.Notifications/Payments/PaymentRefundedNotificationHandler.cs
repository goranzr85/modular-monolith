using Modular.Common.Events;
using Modular.Payments.IntegrationEvents;

namespace Modular.Notifications.Payments;

internal sealed class PaymentRefundedNotificationHandler : IIntegrationEventConsumer<PaymentRefundedIntegrationEvent>
{
    private readonly Inbox _inbox;

    public PaymentRefundedNotificationHandler(Inbox inbox)
    {
        _inbox = inbox;
    }

    public Task ConsumeAsync(PaymentRefundedIntegrationEvent message, CancellationToken cancellationToken) =>
        _inbox.StoreAsync(message, cancellationToken);
}
