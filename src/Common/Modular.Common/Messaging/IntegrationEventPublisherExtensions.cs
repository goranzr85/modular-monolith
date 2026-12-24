using Microsoft.Extensions.Logging;
using Modular.Common.Events;

namespace Modular.Common.Messaging;

public static class IntegrationEventPublisherExtensions
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    public static async Task PublishUntilConfirmedAsync(this IIntegrationEventPublisher publisher, object message, Guid messageId,
        string? causationTraceParent, ILogger logger, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await publisher.PublishAsync(message, messageId, causationTraceParent, cancellationToken);
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Publishing event {EventId} failed; trying again.", messageId);
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }
}
