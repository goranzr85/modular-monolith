using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;

namespace Modular.Notifications.Orders;

internal sealed class OrderPaidNotificationHandler : IIntegrationEventConsumer<OrderPaidIntegrationEvent>
{
    private readonly Inbox _inbox;

    public OrderPaidNotificationHandler(Inbox inbox)
    {
        _inbox = inbox;
    }

    public Task ConsumeAsync(OrderPaidIntegrationEvent message, CancellationToken cancellationToken) =>
        _inbox.StoreAsync(message, cancellationToken);
}
