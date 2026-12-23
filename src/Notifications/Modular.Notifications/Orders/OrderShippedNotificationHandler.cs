using Microsoft.EntityFrameworkCore;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Orders.IntegrationEvents;
using Newtonsoft.Json;

namespace Modular.Notifications.Orders;
internal sealed class OrderShippedNotificationHandler : IIntegrationEventConsumer<OrderShippedIntegrationEvent>
{
    private readonly NotificationDbContext _dbContext;
    private readonly TimeProvider _dateTimeProvider;

    private readonly MessageContext _messageContext;

    public OrderShippedNotificationHandler(NotificationDbContext dbContext, TimeProvider dateTimeProvider,
        MessageContext messageContext)
    {
        _messageContext = messageContext;
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task ConsumeAsync(OrderShippedIntegrationEvent message, CancellationToken cancellationToken)
    {
        Guid messageId = _messageContext.MessageId
            ?? throw new InvalidOperationException("The message has no message id.");

        if (await _dbContext.InboxMessages.AnyAsync(m => m.Id == messageId, cancellationToken))
        {
            return;
        }

        var inboxMessage = new InboxMessage
        {
            Id = messageId,
            MessageType = nameof(OrderShippedIntegrationEvent),
            Payload = JsonConvert.SerializeObject(message, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.All
            }),
            ReceivedAt = _dateTimeProvider.GetUtcNow(),
        };

        await _dbContext.InboxMessages.AddAsync(inboxMessage, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
