using Microsoft.EntityFrameworkCore;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Newtonsoft.Json;

namespace Modular.Notifications;

internal sealed class Inbox
{
    private readonly NotificationDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly MessageContext _messageContext;

    public Inbox(NotificationDbContext dbContext, TimeProvider timeProvider, MessageContext messageContext)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _messageContext = messageContext;
    }

    public async Task StoreAsync(IIntegrationEvent message, CancellationToken cancellationToken)
    {
        Guid messageId = _messageContext.MessageId
            ?? throw new InvalidOperationException("The message has no message id.");

        if (await _dbContext.InboxMessages.AnyAsync(m => m.Id == messageId, cancellationToken))
        {
            return;
        }

        _dbContext.InboxMessages.Add(new InboxMessage
        {
            Id = messageId,
            MessageType = message.GetType().Name,
            Payload = JsonConvert.SerializeObject(message, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.All
            }),
            ReceivedAt = _timeProvider.GetUtcNow(),
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
