using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modular.Common;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Notifications.Customers;
using Modular.Notifications.Infrastructure.NotificationSenders;
using Newtonsoft.Json;
using Quartz;

namespace Modular.Notifications.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
internal sealed class ProcessInboxMessagesJob : IJob
{
    private const int BatchSize = 20;

    private readonly NotificationDbContext _dbContext;
    private readonly INotificationSender _sender;
    private readonly EmailSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ProcessInboxMessagesJob> _logger;

    public ProcessInboxMessagesJob(NotificationDbContext dbContext, INotificationSender sender, IOptions<EmailSettings> settings,
        TimeProvider timeProvider, ILogger<ProcessInboxMessagesJob> logger)
    {
        _dbContext = dbContext;
        _sender = sender;
        _settings = settings.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        using Activity? activity = RabbitMqTelemetry.StartBatchActivity("Notifications inbox.process");

        DateTimeOffset now = _timeProvider.GetUtcNow();
        List<InboxMessage> inboxMessages = await _dbContext.InboxMessages
            .Where(m => m.ProcessedAt == null && (m.NextAttemptAt == null || m.NextAttemptAt <= now))
            .OrderBy(m => m.ReceivedAt)
            .ThenBy(m => m.Id)
            .Take(BatchSize)
            .ToListAsync(CancellationToken.None);

        activity.SetBatchSize(inboxMessages.Count);

        foreach (InboxMessage inboxMessage in inboxMessages)
        {
            if (TryRead(inboxMessage, out IOrderMessage? message, out Guid customerId))
            {
                using IDisposable step = OrderTracing.Start(_logger, "order notification send", message!.OrderId);
                await SendAsync(inboxMessage, message, customerId);
            }

            await _dbContext.SaveChangesAsync(CancellationToken.None);
        }

        _logger.LogBatchProcessed(inboxMessages.Count, "inbox");
    }

    private bool TryRead(InboxMessage inboxMessage, out IOrderMessage? message, out Guid customerId)
    {
        try
        {
            message = JsonConvert.DeserializeObject<IOrderMessage>(inboxMessage.Payload, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.All
            }) ?? throw new InvalidOperationException("The payload deserialized to null.");
            customerId = EmailComposer.CustomerIdOf(message);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No email can be made from message {MessageId} of type {MessageType}; marked as failed.",
                inboxMessage.Id, inboxMessage.MessageType);
            inboxMessage.Fail(ex.Message, _timeProvider.GetUtcNow());
            message = null;
            customerId = Guid.Empty;

            return false;
        }
    }

    private async Task SendAsync(InboxMessage inboxMessage, IOrderMessage message, Guid customerId)
    {
        Customer? customer = await _dbContext.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId, CancellationToken.None);

        if (customer is null)
        {
            TryLater(inboxMessage, $"Customer {customerId} is not known.", null);
            return;
        }

        try
        {
            await _sender.SendAsync(EmailComposer.Compose(message, customer, _settings.ShopUrl), CancellationToken.None);
            inboxMessage.Complete(_timeProvider.GetUtcNow());
        }
        catch (Exception ex)
        {
            TryLater(inboxMessage, ex.Message, ex);
        }
    }

    private void TryLater(InboxMessage inboxMessage, string error, Exception? exception)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();

        if (inboxMessage.TryPostpone(now))
        {
            _logger.LogWarning(exception, "The email for message {MessageId} of type {MessageType} was not sent; trying again at {NextAttemptAt}. {Reason}",
                inboxMessage.Id, inboxMessage.MessageType, inboxMessage.NextAttemptAt, error);
            return;
        }

        inboxMessage.Fail(error, now);
        _logger.LogError(exception, "The email for message {MessageId} of type {MessageType} was not sent in 24 hours and is marked as failed. {Reason}",
            inboxMessage.Id, inboxMessage.MessageType, error);
    }
}
