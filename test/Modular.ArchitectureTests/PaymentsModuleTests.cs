using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Modular.Common.Events;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace Modular.ArchitectureTests;

public sealed class PaymentsModuleTests
{
    private const string OutboxJob = "Modular.Payments.Infrastructure.BackgroundJobs.ProcessOutboxMessagesJob";
    private const string Gateway = "Modular.Payments.Gateway.IPaymentGateway";

    private static readonly Assembly[] Assemblies = Solution.Assemblies(p => p.Folder == "Payments").ToArray();

    private static readonly Architecture Architecture = new ArchLoader().LoadAssemblies(Assemblies).Build();

    [Fact]
    public void Payments_DoesNotUseMarten()
    {
        Assert.DoesNotContain(Assemblies.SelectMany(a => a.GetReferencedAssemblies()), reference => reference.Name == "Marten");
    }

    [Fact]
    public void Payments_PublishesOnlyFromItsOutboxJob()
    {
        Assert.Contains(Assemblies.SelectMany(a => a.GetTypes()), type => type.FullName == OutboxJob);

        Types().That().ResideInAssembly(Assemblies[0], Assemblies[1..])
            .And().DoNotHaveFullName(OutboxJob)
            .And().DoNotHaveFullNameContaining($"{OutboxJob}/")
            .And().DoNotHaveFullNameContaining($"{OutboxJob}+")
            .Should().NotDependOnAny(Types().That().HaveFullName(typeof(IIntegrationEventPublisher).FullName!))
            .Check(Architecture);
    }

    [Fact]
    public void Consumers_OnlyRecordWhatTheGatewayHasToDo()
    {
        string[] consumers = Assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IIntegrationEventConsumer<>)))
            .Select(t => t.FullName!)
            .ToArray();

        Assert.NotEmpty(consumers);

        foreach (string consumer in consumers)
        {
            Types().That().HaveFullNameContaining(consumer)
                .Should().NotDependOnAny(Types().That().HaveFullName(Gateway))
                .Check(Architecture);
        }
    }
}
