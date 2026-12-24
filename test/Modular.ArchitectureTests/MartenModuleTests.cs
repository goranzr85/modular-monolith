using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common.Events;
using Modular.Orders;
using Modular.Warehouse;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;
using Type = System.Type;

namespace Modular.ArchitectureTests;

public sealed class MartenModuleTests
{
    [Fact]
    public void EveryMartenStore_BelongsToOneModuleAndUsesASchemaNamedAfterIt()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:eshop"] = "Host=localhost;Database=eshop;Username=none;Password=none"
            })
            .Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddWarehouseConsumers(configuration);
        services.AddOrderStore(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        Type[] stores = Solution.Assemblies(p => p.IsModule)
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsInterface && typeof(IDocumentStore).IsAssignableFrom(t))
            .ToArray();

        Assert.Equal(2, stores.Length);
        Assert.All(stores, type =>
        {
            IDocumentStore store = (IDocumentStore)provider.GetRequiredService(type);
            string module = type.Assembly.GetName().Name!.Split('.')[1];

            Assert.Equal(module, store.Options.DatabaseSchemaName, ignoreCase: true);
            Assert.Equal(module, store.Options.Events.DatabaseSchemaName, ignoreCase: true);
        });
        Assert.Null(provider.GetService<IDocumentStore>());
    }

    [Theory]
    [InlineData("Orders")]
    [InlineData("Warehouse")]
    public void MartenModules_DoNotUseEntityFramework(string module)
    {
        Assert.DoesNotContain(Solution.Assemblies(p => p.Folder == module).SelectMany(a => a.GetReferencedAssemblies()),
            reference => reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Orders")]
    [InlineData("Warehouse")]
    public void MartenModules_PublishOnlyFromTheirSubscription(string module)
    {
        Assembly[] assemblies = Solution.Assemblies(p => p.Folder == module).ToArray();
        Architecture architecture = new ArchLoader().LoadAssemblies(assemblies).Build();

        Types().That().ResideInAssembly(assemblies[0], assemblies[1..])
            .And().DoNotHaveFullName($"Modular.{module}.IntegrationEventPublisher")
            .And().DoNotHaveFullNameContaining($"Modular.{module}.IntegrationEventPublisher/")
            .And().DoNotHaveFullNameContaining($"Modular.{module}.IntegrationEventPublisher+")
            .Should().NotDependOnAny(Types().That().HaveFullName(typeof(IIntegrationEventPublisher).FullName!))
            .Check(architecture);
    }
}
