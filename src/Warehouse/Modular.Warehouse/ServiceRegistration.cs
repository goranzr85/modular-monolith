using Carter;
using FluentValidation;
using JasperFx;
using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common.Messaging;
using Modular.Warehouse.UseCases.Products;
using Modular.Warehouse.UseCases.Products.Adjusted.Decreased;
using Modular.Warehouse.UseCases.Products.Adjusted.Increased;
using Modular.Warehouse.UseCases.Products.Changed;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Products.Receiving;
using Modular.Warehouse.UseCases.Products.Shipping;
using Modular.Warehouse.UseCases.Reservations.Release;
using Modular.Warehouse.UseCases.Reservations.Reserve;
using Modular.Warehouse.UseCases.Stock.Availability;
using Modular.Warehouse.UseCases.Stock.Get;
using Modular.Warehouse.UseCases.Stock.List;
using Weasel.Core;

namespace Modular.Warehouse;
public static class ServiceRegistration
{
    public static IServiceCollection AddWarehouse(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatorsFromAssembly(typeof(ServiceRegistration).Assembly, includeInternalTypes: true);

        services.AddScoped<ListStockQueryHandler>();
        services.AddScoped<GetStockQueryHandler>();
        services.AddScoped<GetAvailabilityQueryHandler>();
        services.AddScoped<ProductReceivingCommandHandler>();
        services.AddScoped<ProductShippingCommandHandler>();
        services.AddScoped<ManualProductStockIncreaseCommandHandler>();
        services.AddScoped<ManualProductStockDecreaseCommandHandler>();

        string? connectionString = configuration.GetConnectionString("eshop");

        services.AddDbContext<OrderDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, o =>
            {
                o.MigrationsHistoryTable("__EFMigrationsHistory", OrderDbContext.Schema);
                o.MigrationsAssembly(typeof(OrderDbContext).Assembly.FullName);
            });
        });

        services.AddScoped<IntegrationEventPublisher>();
        services.AddScoped<IProductStreamStore, ProductStreamStore>();

        return services;
    }

    public static void AddWarehouseConsumers(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ProductChangedNotificationHandler>();
        services.AddScoped<ReserveStockHandler>();
        services.AddScoped<ReleaseStockHandler>();
        services.AddHostedService<RabbitMqConsumerHostedService<ProductChangedNotificationHandler>>();
        services.AddHostedService<RabbitMqConsumerHostedService<ReserveStockHandler>>();
        services.AddHostedService<RabbitMqConsumerHostedService<ReleaseStockHandler>>();

        string? connectionString = configuration.GetConnectionString("eshop");

        services.AddMartenStore<IWarehouseStore>(sp =>
        {
            var opts = new StoreOptions();
            opts.Connection(connectionString!);
            opts.AutoCreateSchemaObjects = AutoCreate.All;
            opts.UseSystemTextJsonForSerialization();
            opts.Events.StreamIdentity = StreamIdentity.AsString;
            opts.DatabaseSchemaName = "Warehouse";
            opts.Events.DatabaseSchemaName = "Warehouse";
            opts.Events.MetadataConfig.CorrelationIdEnabled = true;

            var publisher = new IntegrationEventPublisher(sp);

            opts.Projections.Subscribe(publisher, projectionOpts =>
            {
                projectionOpts.Name = "IntegrationEvents";
            });

            opts.Projections.Snapshot<Product>(SnapshotLifecycle.Inline);

            return opts;
        })
        .AddAsyncDaemon(DaemonMode.HotCold);
    }
}
