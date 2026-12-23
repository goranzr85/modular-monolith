using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Polly;
using Polly.Registry;
using Quartz;

namespace Modular.Customers.Infrastructure.BackgroundJobs;

[DisallowConcurrentExecution]
public sealed class ProcessOutboxMessagesJob : IJob
{
    private readonly CustomerDbContext _customerDbContext;
    private readonly ILogger<ProcessOutboxMessagesJob> _logger;
    private readonly IIntegrationEventPublisher _publisher;
    private readonly ResiliencePipelineProvider<string> _pipelineProvider;

    public ProcessOutboxMessagesJob(CustomerDbContext customerDbContext, ILogger<ProcessOutboxMessagesJob> logger,
        IIntegrationEventPublisher publisher, ResiliencePipelineProvider<string> pipelineProvider)
    {
        _customerDbContext = customerDbContext;
        _logger = logger;
        _publisher = publisher;
        _pipelineProvider = pipelineProvider;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        using Activity? activity = RabbitMqTelemetry.StartBatchActivity("Customers outbox.process");

        ResiliencePipeline pipeline = _pipelineProvider.GetPipeline(Constants.ResiliencePipelineName);

        int count = await OutboxProcessor.ProcessAsync(_customerDbContext,
            domainEvent => DomainToIntegrationEventConverter.Convert((IDomainEvent)domainEvent),
            (message, outboxMessage) => pipeline.ExecuteAsync(async ct =>
                await _publisher.PublishAsync(message, outboxMessage.Id, outboxMessage.TraceParent, ct),
                CancellationToken.None).AsTask(),
            _logger);

        activity.SetBatchSize(count);
        _logger.LogBatchProcessed(count, "outbox");
    }
}
