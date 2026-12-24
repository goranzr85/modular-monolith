using System.Text.RegularExpressions;
using Carter;
using Marten;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Modular.Authorization;
using Modular.Catalog;
using Modular.Customers;
using Modular.Notifications;
using Modular.Orders;
using Modular.Payments;
using Modular.Warehouse;
using Xunit;

namespace Modular.ArchitectureTests;

public sealed class HostTests : IAsyncLifetime
{
    private static readonly string[] ShopperPermissions = ["customer:own", "order:place", "order:own", "payment:own"];

    private WebApplication _app = null!;

    public Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });

        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = false;
            options.ValidateScopes = false;
        });

        builder.Configuration["ConnectionStrings:eshop"] = "Host=localhost;Database=eshop;Username=none;Password=none";

        builder.Services.AddHealthChecks();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services
            .RegisterCatalogModule(builder.Configuration)
            .RegisterCustomerModule(builder.Configuration)
            .RegisterNotificationsModule(builder.Configuration)
            .RegisterOrderModule(builder.Configuration)
            .AddWarehouse(builder.Configuration)
            .RegisterPaymentsModule(builder.Configuration);
        builder.Services.AddWarehouseConsumers(builder.Configuration);

        _app = builder.Build();
        _app.MapDefaultEndpoints();

        foreach (ICarterModule module in EndpointModules())
        {
            module.AddRoutes(_app);
        }

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public void EveryEndpoint_RequiresAPermissionOrIsExplicitlyAnonymous()
    {
        List<Endpoint> endpoints = ((IEndpointRouteBuilder)_app).DataSources
            .SelectMany(source => source.Endpoints)
            .ToList();

        Assert.True(endpoints.Count >= EndpointModules().Count);

        string[] unprotected = endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Where(e => !e.Metadata.GetOrderedMetadata<AuthorizationPolicy>()
                .SelectMany(policy => policy.Requirements)
                .Any(requirement => requirement is PermissionAuthorizationRequirement { AllowedPermissions.Length: > 0 }))
            .Select(e => e.DisplayName ?? e.ToString()!)
            .ToArray();

        Assert.Empty(unprotected);
    }

    [Fact]
    public void EveryRouteUnderMy_RequiresAShopperPermissionAndACustomerId()
    {
        List<RouteEndpoint> own = ((IEndpointRouteBuilder)_app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/my/", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(own);

        foreach (RouteEndpoint endpoint in own)
        {
            List<IAuthorizationRequirement> requirements = endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>()
                .SelectMany(policy => policy.Requirements)
                .ToList();

            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            Assert.Contains(requirements, r => r is CustomerIdRequirement);
            Assert.All(requirements.OfType<PermissionAuthorizationRequirement>().SelectMany(r => r.AllowedPermissions),
                permission => Assert.Contains(permission, ShopperPermissions));
        }
    }

    [Fact]
    public void TheHost_MapsNoRoutesOfItsOwn()
    {
        string hostFolder = Path.Combine(Solution.Root, "src", "Modular.WebApi");

        string[] mapping = Directory.EnumerateFiles(hostFolder, "*.cs", SearchOption.AllDirectories)
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"\.Map(Get|Post|Put|Patch|Delete|Methods|Group|Fallback)?\(",
                RegexOptions.None, TimeSpan.FromSeconds(1)))
            .ToArray();

        Assert.Empty(mapping);
    }

    [Fact]
    public void EveryModuleStore_UsesASchemaNoOtherModuleUses()
    {
        using IServiceScope scope = _app.Services.CreateScope();

        List<(string Module, string Schema)> stores = DbContextTypes()
            .SelectMany(type => ((DbContext)scope.ServiceProvider.GetRequiredService(type)).Model
                .GetEntityTypes()
                .Where(entity => entity.GetTableName() is not null)
                .Select(entity => (Module: type.Assembly.GetName().Name!, Schema: entity.GetSchema() ?? "public")))
            .ToList();

        IWarehouseStore warehouseStore = _app.Services.GetRequiredService<IWarehouseStore>();
        stores.Add(("Modular.Warehouse", warehouseStore.Options.Events.DatabaseSchemaName));
        stores.Add(("Modular.Warehouse", warehouseStore.Options.DatabaseSchemaName));

        stores = stores.Distinct().ToList();

        Assert.NotEmpty(stores);
        Assert.DoesNotContain(stores, store => store.Schema == "public");
        Assert.DoesNotContain(stores.GroupBy(store => store.Schema, StringComparer.OrdinalIgnoreCase),
            schema => schema.Select(store => store.Module).Distinct().Count() > 1);
    }

    private static List<ICarterModule> EndpointModules() => Solution.Assemblies(p => p.IsModule)
        .SelectMany(a => a.GetTypes())
        .Where(t => !t.IsAbstract && typeof(ICarterModule).IsAssignableFrom(t))
        .Select(t => (ICarterModule)Activator.CreateInstance(t)!)
        .ToList();

    private static IEnumerable<Type> DbContextTypes() => Solution.Assemblies(p => p.IsModule)
        .SelectMany(a => a.GetTypes())
        .Where(t => !t.IsAbstract && typeof(DbContext).IsAssignableFrom(t));
}
