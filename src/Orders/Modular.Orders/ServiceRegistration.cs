using FluentValidation;
using JasperFx;
using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common.Messaging;
using Modular.Orders.UseCases.Common;
using Modular.Orders.UseCases.Orders.Cancel;
using Modular.Orders.UseCases.Orders.Get;
using Modular.Orders.UseCases.Orders.List;
using Modular.Orders.UseCases.Orders.Models;
using Modular.Orders.UseCases.Orders.PaymentSucceeded;
using Modular.Orders.UseCases.Orders.Place;
using Modular.Orders.UseCases.Orders.Ship;
using Modular.Orders.UseCases.Orders.StockRejected;
using Modular.Orders.UseCases.Orders.StockReserved;
using Modular.Orders.UseCases.Products.Changed;
using Weasel.Core;

namespace Modular.Orders;

public static class ServiceRegistration
{
    public const string Schema = "Orders";

    public static IServiceCollection RegisterOrderModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatorsFromAssembly(typeof(ServiceRegistration).Assembly, includeInternalTypes: true);

        services.AddScoped<PlaceOrderCommandHandler>();
        services.AddScoped<CancelOrderCommandHandler>();
        services.AddScoped<ShipOrderCommandHandler>();
        services.AddScoped<GetOrderQueryHandler>();
        services.AddScoped<ListOrdersQueryHandler>();

        return services;
    }

    public static IServiceCollection AddOrderConsumers(this IServiceCollection services)
    {
        services.AddScoped<ProductChangedEventHandler>();
        services.AddScoped<StockReservedHandler>();
        services.AddScoped<StockReservationRejectedHandler>();
        services.AddScoped<PaymentSucceededHandler>();

        services.AddHostedService<RabbitMqConsumerHostedService<ProductChangedEventHandler>>();
        services.AddHostedService<RabbitMqConsumerHostedService<StockReservedHandler>>();
        services.AddHostedService<RabbitMqConsumerHostedService<StockReservationRejectedHandler>>();
        services.AddHostedService<RabbitMqConsumerHostedService<PaymentSucceededHandler>>();

        return services;
    }

    public static IServiceCollection AddOrderStore(this IServiceCollection services, IConfiguration configuration)
    {
        string connectionString = configuration.GetConnectionString("eshop")!;

        services.AddMartenStore<IOrderStore>(sp =>
        {
            StoreOptions options = new();
            options.Connection(connectionString);
            options.AutoCreateSchemaObjects = AutoCreate.All;
            options.UseSystemTextJsonForSerialization(EnumStorage.AsString);
            options.DatabaseSchemaName = Schema;
            options.Events.DatabaseSchemaName = Schema;
            options.Events.StreamIdentity = StreamIdentity.AsGuid;
            options.Events.MetadataConfig.CorrelationIdEnabled = true;
            options.Events.UseMonitoredAdvisoryLock = false;

            options.RegisterDocumentType<UnpublishedEvent>();
            options.Schema.For<Product>().UseOptimisticConcurrency(true);
            options.Schema.For<OrderView>().Index(order => order.CustomerId).Index(order => order.State);
            options.Projections.Snapshot<OrderView>(SnapshotLifecycle.Inline);
            options.Projections.Subscribe(new IntegrationEventPublisher(sp), subscription => subscription.Name = "IntegrationEvents");

            return options;
        })
        .AddAsyncDaemon(DaemonMode.HotCold);

        return services;
    }
}
