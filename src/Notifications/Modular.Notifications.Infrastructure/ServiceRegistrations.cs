using Microsoft.Extensions.DependencyInjection;
using Modular.Notifications.Infrastructure.BackgroundJobs;
using Modular.Notifications.Infrastructure.NotificationSenders;
using Quartz;

namespace Modular.Notifications.Infrastructure;
public static class ServiceRegistrations
{
    public static IServiceCollection RegisterNotificationsBackgroundJobs(this IServiceCollection services, TimeSpan? jobInterval = null)
    {
        services.AddEmailSender();
        services.RegisterQuartz(jobInterval ?? TimeSpan.FromSeconds(2));

        return services;
    }

    internal static IServiceCollection AddEmailSender(this IServiceCollection services)
    {
        services.AddOptions<EmailSettings>()
            .BindConfiguration(EmailSettings.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<INotificationSender, EmailNotificationsSender>();

        return services;
    }

    private static void RegisterQuartz(this IServiceCollection services, TimeSpan jobInterval)
    {
        services.AddQuartz(configure =>
        {
            var jobKey = new JobKey("NotificationsProcessOutboxMessagesJob");

            configure.AddJob<ProcessInboxMessagesJob>(jobKey, job =>
            {
                job.WithDescription("Send emails for the messages in the notifications inbox")
                    .Build();
            })
            .AddTrigger(trigger => trigger.ForJob(jobKey)
                                        .WithSimpleSchedule(schedule => schedule.WithInterval(jobInterval)
                                        .RepeatForever()));

        });


        // Register the Quartz.NET service and configure it to block shutdown until jobs are complete.
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
    }
}
