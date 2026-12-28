using Microsoft.Extensions.DependencyInjection;
using Modular.Payments.Infrastructure.BackgroundJobs;
using Polly;
using Quartz;

namespace Modular.Payments.Infrastructure;

public static class ServiceRegistrations
{
    public static IServiceCollection RegisterPaymentsBackgroundJobs(this IServiceCollection services, TimeSpan? jobInterval = null,
        bool usesFakeGateway = true)
    {
        TimeSpan interval = jobInterval ?? TimeSpan.FromSeconds(2);

        services.AddQuartz(configure =>
        {
            configure.AddRepeatedJob<ProcessOutboxMessagesJob>("PaymentsProcessOutboxMessagesJob",
                "Process outbox messages for the payments module", interval);
            configure.AddRepeatedJob<CallGatewayJob>("PaymentsCallGatewayJob", "Cancel and refund payments at the gateway", interval);

            if (usesFakeGateway)
            {
                configure.AddRepeatedJob<ReportFakeRefundsJob>("PaymentsReportFakeRefundsJob",
                    "Report the refunds of the fake gateway as completed", interval);
            }
        });

        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        services.AddResiliencePipeline(Constants.ResiliencePipelineName, builder => builder.AddRetry(new Polly.Retry.RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<Exception>(),
            Delay = TimeSpan.FromSeconds(2),
            MaxRetryAttempts = 3,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true
        }));

        return services;
    }

    private static void AddRepeatedJob<TJob>(this IServiceCollectionQuartzConfigurator configure, string name, string description, TimeSpan interval)
        where TJob : IJob
    {
        JobKey jobKey = new(name);

        configure.AddJob<TJob>(jobKey, job => job.WithDescription(description));
        configure.AddTrigger(trigger => trigger.ForJob(jobKey)
            .WithSimpleSchedule(schedule => schedule.WithInterval(interval).RepeatForever()));
    }
}
