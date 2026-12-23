using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Orders;
using Polly;
using Polly.Registry;
using Quartz;

namespace Modular.Orders.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
public sealed class ProcessOutboxMessagesJob : IJob
{
    private readonly OrderDbContext _orderDbContext;
    private readonly ILogger<ProcessOutboxMessagesJob> _logger;
    private readonly IIntegrationEventPublisher _publisher;
    private readonly ResiliencePipelineProvider<string> _pipelineProvider;

    public ProcessOutboxMessagesJob(OrderDbContext orderDbContext, ILogger<ProcessOutboxMessagesJob> logger,
        IIntegrationEventPublisher publisher, ResiliencePipelineProvider<string> pipelineProvider)
    {
        _orderDbContext = orderDbContext;
        _logger = logger;
        _publisher = publisher;
        _pipelineProvider = pipelineProvider;
    }


    public async Task Execute(IJobExecutionContext context)
    {
        using Activity? activity = RabbitMqTelemetry.StartBatchActivity("Orders outbox.process");

        ResiliencePipeline pipeline = _pipelineProvider.GetPipeline(Constants.ResiliencePipelineName);

        int count = await OutboxProcessor.ProcessAsync(_orderDbContext,
            domainEvent => domainEvent,
            (message, outboxMessage) => pipeline.ExecuteAsync(async ct =>
                await _publisher.PublishAsync(message, outboxMessage.Id, outboxMessage.TraceParent, ct),
                CancellationToken.None).AsTask(),
            _logger);

        activity.SetBatchSize(count);
        _logger.LogBatchProcessed(count, "outbox");
    }
}
