using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace Modular.Common.Messaging;

public static class OutboxProcessor
{
    private const int BatchSize = 20;
    private const int MaxErrorLength = 3000;

    public static async Task<int> ProcessAsync(DbContext dbContext, Func<object, object> toMessage,
        Func<object, OutboxMessage, Task> publish, ILogger logger)
    {
        List<OutboxMessage> outboxMessages = await dbContext.Set<OutboxMessage>()
            .Where(m => m.ProcessedOnUtc == null)
            .OrderBy(m => m.OccurredOnUtc)
            .ThenBy(m => m.Id)
            .Take(BatchSize)
            .ToListAsync(CancellationToken.None);

        foreach (OutboxMessage outboxMessage in outboxMessages)
        {
            if (TryCreateMessage(outboxMessage, toMessage, logger, out object? message))
            {
                try
                {
                    await publish(message!, outboxMessage);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Publishing outbox message {MessageId} failed; it stays pending.", outboxMessage.Id);
                    break;
                }
            }

            outboxMessage.ProcessedOnUtc = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }

        return outboxMessages.Count;
    }

    private static bool TryCreateMessage(OutboxMessage outboxMessage, Func<object, object> toMessage, ILogger logger,
        out object? message)
    {
        try
        {
            object domainEvent = JsonConvert.DeserializeObject(outboxMessage.Content, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.All
            }) ?? throw new InvalidOperationException("The content deserialized to null.");

            message = toMessage(domainEvent);
            JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), RabbitMqJsonOptions.Default);

            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Outbox message {MessageId} of type {Type} can never be published; recorded as failed.",
                outboxMessage.Id, outboxMessage.Type);

            string error = ex.ToString();
            outboxMessage.Error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
            message = null;

            return false;
        }
    }
}
