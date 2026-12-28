using Modular.Common.Events;
using Modular.Orders.IntegrationEvents;

namespace Modular.Notifications.Orders;

internal sealed class OrderCanceledNotificationHandler : IIntegrationEventConsumer<OrderCanceledIntegrationEvent>
{
    private readonly Inbox _inbox;

    public OrderCanceledNotificationHandler(Inbox inbox)
    {
        _inbox = inbox;
    }

    public Task ConsumeAsync(OrderCanceledIntegrationEvent message, CancellationToken cancellationToken) =>
        _inbox.StoreAsync(message, cancellationToken);
}
