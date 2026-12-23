using System.Reflection;
using System.Runtime.CompilerServices;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Carter;
using Modular.Common.Events;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;
using Type = System.Type;

namespace Modular.ArchitectureTests;

public sealed class TypeTests
{
    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(Solution.Assemblies(p => p.IsModule).ToArray())
        .Build();

    private static readonly Type[] ModuleTypes = Solution.Assemblies(p => p.IsModule)
        .SelectMany(a => a.GetTypes())
        .Where(t => !t.IsDefined(typeof(CompilerGeneratedAttribute)) && !t.IsNested)
        .ToArray();

    public static TheoryData<string> Modules => new(Solution.Modules);

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_DependsOnOtherModulesOnlyThroughTheirContracts(string module)
    {
        Assembly[] own = Solution.Assemblies(p => p.IsModule && p.Folder == module).ToArray();
        Assembly[] otherInternals = Solution.Assemblies(p => p.IsModule && p.Folder != module && !p.IsContracts).ToArray();

        Types().That().ResideInAssembly(own[0], own[1..])
            .Should().NotDependOnAny(Types().That().ResideInAssembly(otherInternals[0], otherInternals[1..]))
            .Check(Architecture);
    }

    [Fact]
    public void NoType_IsBothADomainEventAndAPublicMessage()
    {
        Assert.DoesNotContain(ModuleTypes, t => IsDomainEvent(t) && IsPublicMessage(t));
    }

    [Fact]
    public void PublicMessages_LiveInContractProjects()
    {
        HashSet<Assembly> contracts = Solution.Assemblies(p => p.IsContracts).ToHashSet();

        Assert.DoesNotContain(ModuleTypes, t => IsPublicMessage(t) && !contracts.Contains(t.Assembly));
        Assert.DoesNotContain(ModuleTypes, t => IsDomainEvent(t) && contracts.Contains(t.Assembly));
    }

    [Fact]
    public void ContractTypes_ResideInTheContractNamespace()
    {
        string[] misplaced = Solution.Assemblies(p => p.IsContracts)
            .SelectMany(a => a.GetExportedTypes())
            .Where(t => t.Namespace != t.Assembly.GetName().Name)
            .Select(t => t.FullName!)
            .ToArray();

        Assert.Empty(misplaced);
    }

    [Fact]
    public void EndpointsCommandsAndTheirHandlers_ResideUnderUseCases()
    {
        Type[] useCaseTypes = ModuleTypes
            .Where(t => typeof(ICarterModule).IsAssignableFrom(t) || HasSuffix(t, "Command", "CommandHandler", "CommandValidator"))
            .ToArray();

        Assert.NotEmpty(useCaseTypes);
        Assert.DoesNotContain(useCaseTypes, t => !t.Namespace!.StartsWith($"Modular.{ModuleOf(t)}.UseCases.", StringComparison.Ordinal));
    }

    [Fact]
    public void CommandsHandlersAndValidators_ShareTheNamespaceOfTheirUseCase()
    {
        Type[] commands = ModuleTypes.Where(t => HasSuffix(t, "Command")).ToArray();

        Assert.NotEmpty(commands);
        Assert.DoesNotContain(ModuleTypes, t => HasSuffix(t, "CommandHandler", "CommandValidator")
            && !commands.Any(c => c.Namespace == t.Namespace));
    }

    [Fact]
    public void Slices_DoNotUseTheHandlersOfOtherSlices()
    {
        Type[] handlers = ModuleTypes.Where(t => HasSuffix(t, "CommandHandler")).ToArray();

        Assert.NotEmpty(handlers);

        foreach (Type handler in handlers)
        {
            Types().That().ResideInNamespaceMatching(@"\.UseCases\.")
                .And().DoNotResideInNamespace(handler.Namespace!)
                .Should().NotDependOnAny(Types().That().HaveFullName(handler.FullName!))
                .Check(Architecture);
        }
    }

    [Fact]
    public void HandlersCommandsAndConsumers_AreInternal()
    {
        Type[] types = ModuleTypes
            .Where(t => !t.IsInterface && (IsConsumer(t) || HasSuffix(t, "Handler", "Command", "Consumer")))
            .ToArray();

        Assert.NotEmpty(types);
        Assert.DoesNotContain(types, t => t.IsPublic);
    }

    [Theory]
    [InlineData("Catalog")]
    [InlineData("Customers")]
    [InlineData("Notifications")]
    public void EntityFrameworkModules_DoNotUseMarten(string module)
    {
        Assert.DoesNotContain(ReferencedAssemblies(module), name => name == "Marten");
    }

    [Theory]
    [InlineData("Catalog")]
    [InlineData("Customers")]
    [InlineData("Notifications")]
    public void CoreProjects_DoNotPublishMessagesThemselves(string module)
    {
        Types().That().ResideInAssembly(Assembly.Load($"Modular.{module}"))
            .Should().NotDependOnAny(Types().That().HaveFullName(typeof(IIntegrationEventPublisher).FullName!))
            .Check(Architecture);
    }

    [Fact]
    public void Notifications_PublishesNothing()
    {
        Assembly[] assemblies = Solution.Assemblies(p => p.Folder == "Notifications").ToArray();

        Types().That().ResideInAssembly(assemblies[0], assemblies[1..])
            .Should().NotDependOnAny(Types().That().HaveFullName(typeof(IIntegrationEventPublisher).FullName!))
            .Check(Architecture);
    }

    private static IEnumerable<string> ReferencedAssemblies(string module) => Solution
        .Assemblies(p => p.Folder == module)
        .SelectMany(a => a.GetReferencedAssemblies())
        .Select(a => a.Name!);

    private static string ModuleOf(Type type) => type.Assembly.GetName().Name!.Split('.')[1];

    private static bool HasSuffix(Type type, params string[] suffixes) =>
        suffixes.Any(s => type.Name.EndsWith(s, StringComparison.Ordinal));

    private static bool IsDomainEvent(Type type) => !type.IsInterface && typeof(IDomainEvent).IsAssignableFrom(type);

    private static bool IsPublicMessage(Type type) => !type.IsInterface
        && (typeof(IIntegrationEvent).IsAssignableFrom(type) || typeof(IIntegrationCommand).IsAssignableFrom(type));

    private static bool IsConsumer(Type type) => type.GetInterfaces()
        .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IIntegrationEventConsumer<>));
}
