using Carter;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Modular.Authorization;
using Modular.Catalog;
using Modular.Catalog.Infrastructure;
using Modular.Catalog.Seeding;
using Modular.Common.Events;
using Modular.Common.Messaging;
using Modular.Customers;
using Modular.Customers.Infrastructure;
using Modular.Notifications;
using Modular.Notifications.Infrastructure;
using Modular.Orders;
using Modular.Orders.Infrastructure;
using Modular.Payments;
using Modular.Payments.Infrastructure;
using Modular.Warehouse;
using Modular.Warehouse.Seeding;
using Modular.WebApi;
using Modular.WebApi.MIddlewares;

const string AngularClientCorsPolicy = "AngularClient";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

bool seedEnabled = builder.Configuration.GetValue("Seed:Enabled", builder.Environment.IsDevelopment());

if (seedEnabled && builder.Environment.IsProduction())
{
    throw new InvalidOperationException("Seed:Enabled is not allowed in Production.");
}

PaymentSettings.Validate(builder.Configuration, builder.Environment.IsProduction());

builder.Services.AddSwagger(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddPolicy(AngularClientCorsPolicy, policy =>
    {
        policy.WithOrigins("http://localhost:4200", "https://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

TimeSpan jobInterval = builder.Configuration.GetValue("Jobs:Interval", TimeSpan.FromSeconds(2));

builder.Services
    .RegisterCustomerModule(builder.Configuration)
    .RegisterCustomersBackgroundJobs(jobInterval);
builder.Services
    .RegisterCatalogModule(builder.Configuration)
    .RegisterCatalogsBackgroundJobs(jobInterval);

builder.Services
    .RegisterNotificationsModule(builder.Configuration)
    .RegisterNotificationsBackgroundJobs(jobInterval);

builder.Services
    .RegisterOrderModule(builder.Configuration)
    .RegisterOrdersBackgroundJobs();

builder.Services
    .RegisterPaymentsModule(builder.Configuration)
    .RegisterPaymentsBackgroundJobs(jobInterval, PaymentSettings.UsesFakeGateway(builder.Configuration));

builder.Services.AddWarehouse(builder.Configuration);

builder.Services.AddCarter();
builder.Services.AddExceptionHandler<CustomExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddCors(options =>
{
    options.AddPolicy("spa", policy => policy
        .WithOrigins("http://localhost:4200")
        .AllowAnyHeader()
        .AllowAnyMethod());
});

builder.Services.AddAuthentication()
    .AddKeycloakJwtBearer("keycloak", realm: "eshop-realm", options =>
{
    options.RequireHttpsMetadata = false;
    options.Audience = "account";
});

builder.AddRabbitMQClient("rabbitmq");

builder.Services.AddSingleton<IIntegrationEventPublisher, RabbitMqIntegrationEventPublisher>();

builder.Services.AddOrderConsumers();
builder.Services.AddNotificationConsumers();
builder.Services.AddPaymentConsumers();
builder.Services.AddWarehouseConsumers(builder.Configuration);
builder.Services.AddOrderStore(builder.Configuration);

builder.Services.AddTransient<IClaimsTransformation, KeycloakRolesClaimsTransformation>();

builder.Services.AddAuthorization();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    await sp.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<CustomerDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<NotificationDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<PaymentsDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<IWarehouseStore>().Storage.ApplyAllConfiguredChangesToDatabaseAsync();
    await sp.GetRequiredService<IOrderStore>().Storage.ApplyAllConfiguredChangesToDatabaseAsync();
}

if (seedEnabled)
{
    await app.Services.SeedCatalogAsync();
    await app.Services.SeedWarehouseAsync();
}

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseCors(AngularClientCorsPolicy);
    app.UseSwagger(builder.Configuration);
}

app.UseCors("spa");

app.UseAuthentication();

app.UseAuthorization();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.MapCarter();

await app.RunAsync();
