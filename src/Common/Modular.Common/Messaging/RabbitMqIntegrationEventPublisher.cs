using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using RabbitMQ.Client;

namespace Modular.Common.Messaging;

public sealed class RabbitMqIntegrationEventPublisher : IIntegrationEventPublisher
{
    private static readonly TimeSpan ConfirmationTimeout = TimeSpan.FromSeconds(10);

    private static readonly CreateChannelOptions ConfirmingChannel = new(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true);

    private readonly IConnection _connection;
    private readonly ILogger<RabbitMqIntegrationEventPublisher> _logger;

    public RabbitMqIntegrationEventPublisher(IConnection connection, ILogger<RabbitMqIntegrationEventPublisher> logger)
    {
        _connection = connection;
        _logger = logger;
    }

    public Task PublishAsync(object message, string? causationTraceParent = null, CancellationToken cancellationToken = default) =>
        PublishAsync(message, Guid.NewGuid(), causationTraceParent, cancellationToken);

    public async Task PublishAsync(object message, Guid messageId, string? causationTraceParent = null, CancellationToken cancellationToken = default)
    {
        Type messageType = message.GetType();
        string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(messageType);

        using Activity? activity = RabbitMqTelemetry.ActivitySource.StartActivity(
            $"{exchange} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination", exchange);
        activity?.SetTag("messaging.destination_kind", "fanout");
        activity?.SetTag("messaging.message.type", messageType.FullName);
        activity?.SetTag("messaging.message.id", messageId);

        Guid? orderId = (message as IOrderMessage)?.OrderId;

        if (orderId is not null)
        {
            activity?.SetTag(OrderTracing.OrderIdKey, orderId.ToString());
        }

        using IDisposable? orderScope = orderId is null ? null : OrderTracing.BeginLogScope(_logger, orderId.Value);

        if (activity is not null && causationTraceParent is not null
            && ActivityContext.TryParse(causationTraceParent, traceState: null, isRemote: true, out ActivityContext causationContext))
        {
            activity.AddLink(new ActivityLink(causationContext));
        }

        await using IChannel channel = await _connection.CreateChannelAsync(ConfirmingChannel, cancellationToken);

        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(message, messageType, RabbitMqJsonOptions.Default);

        BasicProperties properties = new()
        {
            Persistent = true,
            MessageId = messageId.ToString(),
            Type = messageType.FullName
        };

        if (activity is not null)
        {
            properties.Headers ??= new Dictionary<string, object?>();
            DistributedContextPropagator.Current.Inject(activity, properties, static (carrier, key, value) =>
            {
                ((BasicProperties)carrier!).Headers![key] = value;
            });
        }

        try
        {
            using CancellationTokenSource confirmation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            confirmation.CancelAfter(ConfirmationTimeout);

            await channel.BasicPublishAsync(exchange, routingKey: string.Empty, mandatory: false,
                basicProperties: properties, body: body, cancellationToken: confirmation.Token);

            RabbitMqTelemetry.MessagesPublished.Add(1, new KeyValuePair<string, object?>("messaging.destination", exchange));
            _logger.LogInformation("Published {MessageType} {MessageId} to exchange {Exchange}.", messageType.FullName, messageId, exchange);
        }
        catch (Exception ex)
        {
            activity.RecordException(ex);
            throw;
        }
    }
}
