using Microsoft.Extensions.DependencyInjection;
using Modular.Orders.Infrastructure.BackgroundJobs;
using Quartz;

namespace Modular.Orders.Infrastructure;

public static class ServiceRegistrations
{
    public static IServiceCollection RegisterOrdersBackgroundJobs(this IServiceCollection services, TimeSpan? jobInterval = null)
    {
        services.AddQuartz(configure =>
        {
            JobKey jobKey = new(nameof(CheckWaitingOrdersJob));

            configure.AddJob<CheckWaitingOrdersJob>(jobKey, job => job
                .WithDescription("Cancel orders that were not paid in time and report orders that wait too long for their stock"));
            configure.AddTrigger(trigger => trigger.ForJob(jobKey)
                .WithSimpleSchedule(schedule => schedule.WithInterval(jobInterval ?? TimeSpan.FromMinutes(1)).RepeatForever()));
        });

        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        return services;
    }
}
