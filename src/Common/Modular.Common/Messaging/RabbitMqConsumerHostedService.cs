using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modular.Common.Events;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Modular.Common.Messaging;

// Generic consumer host: reflects over every closed IIntegrationEventConsumer<T> that TConsumer implements,
// binds one durable queue (named after TConsumer) to the fanout exchange for each T, and dispatches incoming
// messages by their AMQP "type" property. Replaces MassTransit's per-consumer receive endpoint + retry.
public sealed class RabbitMqConsumerHostedService<TConsumer> : BackgroundService
    where TConsumer : class
{
    private readonly IConnection _connection;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RabbitMqConsumerHostedService<TConsumer>> _logger;
    private readonly string _queueName;
    private readonly IReadOnlyDictionary<string, MessageHandler> _handlersByTypeName;
    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private readonly CancellationTokenSource _shutdown = new();
    private IChannel? _channel;
    private bool _disposed;

    public RabbitMqConsumerHostedService(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger<RabbitMqConsumerHostedService<TConsumer>> logger,
        IOptions<RabbitMqConsumerOptions>? options = null)
    {
        _retryDelays = (options?.Value ?? new RabbitMqConsumerOptions()).RetryDelays;
        _connection = connection;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _queueName = RabbitMqIntegrationEventNaming.QueueFor(typeof(TConsumer));
        _handlersByTypeName = BuildHandlers();

        if (_handlersByTypeName.Count == 0)
        {
            throw new InvalidOperationException(
                $"{typeof(TConsumer).Name} does not implement IIntegrationEventConsumer<T> for any message type.");
        }
    }

    // Topology setup and BasicConsumeAsync happen here (awaited to completion) rather than in ExecuteAsync:
    // BackgroundService.StartAsync does not wait for ExecuteAsync to reach its first await, so a publish
    // issued right after StartAsync() returns could otherwise race the consumer's own queue binding.
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

        string deadLetterExchange = $"{_queueName}.dlx";
        string deadLetterQueue = $"{_queueName}.dlq";

        await _channel.ExchangeDeclareAsync(deadLetterExchange, ExchangeType.Fanout, durable: true,
            cancellationToken: cancellationToken);
        await _channel.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: cancellationToken);
        await _channel.QueueBindAsync(deadLetterQueue, deadLetterExchange, routingKey: string.Empty,
            cancellationToken: cancellationToken);

        Dictionary<string, object?> queueArguments = new() { ["x-dead-letter-exchange"] = deadLetterExchange };
        await _channel.QueueDeclareAsync(_queueName, durable: true, exclusive: false, autoDelete: false,
            arguments: queueArguments, cancellationToken: cancellationToken);

        foreach (MessageHandler handler in _handlersByTypeName.Values)
        {
            string exchange = RabbitMqIntegrationEventNaming.ExchangeFor(handler.MessageType);
            await _channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(_queueName, exchange, routingKey: string.Empty,
                cancellationToken: cancellationToken);
        }

        await _channel.BasicQosAsync(0, prefetchCount: 10, global: false, cancellationToken: cancellationToken);

        // CancellationToken.None: in-flight message handling must run to completion even during shutdown -
        // tying it to the host's stopping token would cancel a handler mid-retry, poisoning every remaining
        // attempt with an already-cancelled token and wrongly dead-lettering a message that was never broken,
        // just interrupted by a normal deploy/restart.
        AsyncEventingBasicConsumer consumer = new(_channel);
        consumer.ReceivedAsync += (_, ea) => HandleMessageAsync(ea, CancellationToken.None);

        await _channel.BasicConsumeAsync(_queueName, autoAck: false, consumer, cancellationToken: cancellationToken);

        await base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_disposed)
        {
            await _shutdown.CancelAsync();
        }

        await base.StopAsync(cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Delay(Timeout.Infinite, stoppingToken);

    private async Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        // _channel is assigned in StartAsync before this handler can ever run (it is only wired up as the
        // consumer's ReceivedAsync callback after that assignment), but that ordering isn't visible to
        // nullable analysis across methods.
        IChannel channel = _channel!;

        string? typeName = ea.BasicProperties.Type;

        ActivityContext parentContext = ExtractParentContext(ea.BasicProperties);
        using Activity? activity = RabbitMqTelemetry.ActivitySource.StartActivity(
            $"{_queueName} process", ActivityKind.Consumer, parentContext);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination", _queueName);
        activity?.SetTag("messaging.message.type", typeName);
        Guid? messageId = Guid.TryParse(ea.BasicProperties.MessageId, out Guid parsedId) ? parsedId : null;
        activity?.SetTag("messaging.message.id", messageId);

        long startTimestamp = Stopwatch.GetTimestamp();
        var metricTag = new KeyValuePair<string, object?>("messaging.destination", _queueName);

        if (typeName is null || !_handlersByTypeName.TryGetValue(typeName, out MessageHandler? handler))
        {
            activity?.SetStatus(ActivityStatusCode.Error, $"Unrecognized message type '{typeName}'.");
            _logger.LogWarning("Queue {Queue} received an unrecognized message type {Type}; dead-lettering.",
                _queueName, typeName);
            RabbitMqTelemetry.MessagesDeadLettered.Add(1, metricTag);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false,
                cancellationToken: stoppingToken);
            return;
        }

        object? message;
        try
        {
            message = JsonSerializer.Deserialize(ea.Body.Span, handler.MessageType, RabbitMqJsonOptions.Default);
        }
        catch (JsonException ex)
        {
            activity.RecordException(ex);
            _logger.LogError(ex, "Queue {Queue} failed to deserialize message of type {Type}; dead-lettering.",
                _queueName, typeName);
            RabbitMqTelemetry.MessagesDeadLettered.Add(1, metricTag);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false,
                cancellationToken: stoppingToken);
            return;
        }

        if (message is null)
        {
            activity?.SetStatus(ActivityStatusCode.Error, $"Deserialized a null message of type '{typeName}'.");
            _logger.LogError("Queue {Queue} deserialized a null message of type {Type}; dead-lettering.",
                _queueName, typeName);
            RabbitMqTelemetry.MessagesDeadLettered.Add(1, metricTag);
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false,
                cancellationToken: stoppingToken);
            return;
        }

        using IDisposable? orderScope = message is IOrderMessage orderMessage
            ? OrderTracing.Continue(_logger, orderMessage.OrderId)
            : null;

        int maxAttempts = _retryDelays.Count + 1;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();

                if (scope.ServiceProvider.GetService<MessageContext>() is { } messageContext)
                {
                    messageContext.MessageId = messageId;
                }

                TConsumer consumer = scope.ServiceProvider.GetRequiredService<TConsumer>();
                await handler.Invoke(consumer, message, stoppingToken);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                RabbitMqTelemetry.MessagesConsumed.Add(1, metricTag);
                RabbitMqTelemetry.ConsumeDuration.Record(
                    Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds, metricTag);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                _logger.LogWarning(ex,
                    "Queue {Queue} attempt {Attempt}/{MaxAttempts} failed for message {MessageId} of type {Type}; retrying.",
                    _queueName, attempt, maxAttempts, messageId, typeName);

                if (!await PauseAsync(_retryDelays[attempt - 1]))
                {
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true,
                        cancellationToken: stoppingToken);
                    return;
                }
            }
            catch (Exception ex)
            {
                activity.RecordException(ex);
                _logger.LogError(ex,
                    "Queue {Queue} giving up on message {MessageId} of type {Type} after {MaxAttempts} attempts; dead-lettering.",
                    _queueName, messageId, typeName, maxAttempts);
                RabbitMqTelemetry.MessagesDeadLettered.Add(1, metricTag);
                RabbitMqTelemetry.ConsumeDuration.Record(
                    Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds, metricTag);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }
        }
    }

    private async Task<bool> PauseAsync(TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay, _shutdown.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static ActivityContext ExtractParentContext(IReadOnlyBasicProperties properties)
    {
        DistributedContextPropagator.Current.ExtractTraceIdAndState(properties, HeaderGetter,
            out string? traceParent, out string? traceState);

        if (traceParent is not null && ActivityContext.TryParse(traceParent, traceState, isRemote: true, out ActivityContext context))
        {
            return context;
        }

        return default;
    }

    private static void HeaderGetter(object? carrier, string fieldName, out string? fieldValue, out IEnumerable<string>? fieldValues)
    {
        fieldValues = null;
        fieldValue = null;

        if (carrier is IReadOnlyBasicProperties { Headers: not null } properties
            && properties.Headers.TryGetValue(fieldName, out object? raw))
        {
            fieldValue = raw switch
            {
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                string str => str,
                _ => null
            };
        }
    }

    private static IReadOnlyDictionary<string, MessageHandler> BuildHandlers()
    {
        Dictionary<string, MessageHandler> handlers = new();

        foreach (Type consumerInterface in typeof(TConsumer).GetInterfaces())
        {
            if (!consumerInterface.IsGenericType
                || consumerInterface.GetGenericTypeDefinition() != typeof(IIntegrationEventConsumer<>))
            {
                continue;
            }

            Type messageType = consumerInterface.GetGenericArguments()[0];
            MethodInfo consumeMethod = consumerInterface.GetMethod(nameof(IIntegrationEventConsumer<object>.ConsumeAsync))!;

            Task Invoke(TConsumer consumer, object message, CancellationToken ct) =>
                (Task)consumeMethod.Invoke(consumer, [message, ct])!;

            handlers[messageType.FullName!] = new MessageHandler(messageType, Invoke);
        }

        return handlers;
    }

    public override void Dispose()
    {
        _disposed = true;
        _channel?.Dispose();
        _shutdown.Dispose();
        base.Dispose();
    }

    private sealed record MessageHandler(Type MessageType, Func<TConsumer, object, CancellationToken, Task> Invoke);
}
