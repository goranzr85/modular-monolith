using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modular.Common;
using Modular.Common.Messaging;
using Modular.Payments.Gateway;
using Modular.Payments.UseCases.Cancel;
using Modular.Payments.UseCases.ClientSecret;
using Modular.Payments.UseCases.FakeResult;
using Modular.Payments.UseCases.Get;
using Modular.Payments.UseCases.List;
using Modular.Payments.UseCases.Request;

namespace Modular.Payments;

public static class ServiceRegistration
{
    public static IServiceCollection RegisterPaymentsModule(this IServiceCollection services, IConfiguration configuration)
    {
        string? connectionString = configuration.GetConnectionString("eshop");

        services.TryAddSingleton<EventsToOutboxMessagesInterceptors>();
        services.AddDbContext<PaymentsDbContext>((sp, options) => options
            .UseNpgsql(connectionString, o =>
            {
                o.MigrationsHistoryTable("__EFMigrationsHistory", PaymentsDbContext.Schema);
                o.MigrationsAssembly(typeof(PaymentsDbContext).Assembly.FullName);
            })
            .AddInterceptors(sp.GetRequiredService<EventsToOutboxMessagesInterceptors>()));

        services.AddSingleton<FakePaymentGateway>();
        services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<FakePaymentGateway>());
        services.AddScoped<GatewayResultRecorder>();

        services.AddScoped<GetPaymentQueryHandler>();
        services.AddScoped<ListPaymentsQueryHandler>();
        services.AddScoped<GetClientSecretCommandHandler>();
        services.AddScoped<ReportFakeResultCommandHandler>();

        return services;
    }

    public static IServiceCollection AddPaymentConsumers(this IServiceCollection services)
    {
        services.AddScoped<RequestPaymentHandler>();
        services.AddScoped<CancelPaymentHandler>();

        services.AddHostedService<RabbitMqConsumerHostedService<RequestPaymentHandler>>();
        services.AddHostedService<RabbitMqConsumerHostedService<CancelPaymentHandler>>();

        return services;
    }
}
