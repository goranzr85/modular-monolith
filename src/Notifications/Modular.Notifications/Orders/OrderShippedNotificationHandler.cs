using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;

namespace Modular.Notifications.Orders;

internal sealed class OrderShippedNotificationHandler : IIntegrationEventConsumer<OrderShippedIntegrationEvent>
{
    private readonly Inbox _inbox;

    public OrderShippedNotificationHandler(Inbox inbox)
    {
        _inbox = inbox;
    }

    public Task ConsumeAsync(OrderShippedIntegrationEvent message, CancellationToken cancellationToken) =>
        _inbox.StoreAsync(message, cancellationToken);
}
