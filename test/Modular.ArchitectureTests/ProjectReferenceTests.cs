using Xunit;

namespace Modular.ArchitectureTests;

public sealed class ProjectReferenceTests
{
    [Fact]
    public void ModuleProjects_ReferenceOnlyTheirOwnModuleCommonAndOtherContracts()
    {
        Assert.Empty(Violations(
            source => source.IsModule && !source.IsContracts,
            (source, target) => target.Folder == source.Folder || target.Folder == "Common" || (target.IsModule && target.IsContracts)));
    }

    [Fact]
    public void ContractProjects_ReferenceOnlyCommonAndOtherContracts()
    {
        Assert.Empty(Violations(
            source => source.IsContracts,
            (_, target) => target.Folder == "Common" || target.IsContracts));
    }

    [Fact]
    public void CommonProjects_ReferenceOnlyCommonProjects()
    {
        Assert.Empty(Violations(
            source => source.Folder == "Common",
            (_, target) => target.Folder == "Common"));
    }

    [Fact]
    public void OnlyTheWebApi_ReferencesModules()
    {
        Assert.Empty(Violations(
            source => !source.IsModule && source.Name != "Modular.WebApi",
            (_, target) => !target.IsModule));
    }

    [Fact]
    public void ContractProjects_AreNamedAfterTheirModule()
    {
        string[] misnamed = Solution.Projects
            .Where(p => p.IsModule && (p.Name.Contains("Integration", StringComparison.Ordinal) || p.Name.Contains("Contracts", StringComparison.Ordinal)))
            .Where(p => p.Name != $"Modular.{p.Folder}.IntegrationEvents")
            .Select(p => p.Name)
            .ToArray();

        Assert.Empty(misnamed);
    }

    private static List<string> Violations(Func<SourceProject, bool> sources, Func<SourceProject, SourceProject, bool> isAllowed)
    {
        List<SourceProject> checkedProjects = Solution.Projects.Where(sources).ToList();

        Assert.NotEmpty(checkedProjects);

        return checkedProjects
            .SelectMany(source => source.References
                .Select(reference => Solution.Projects.Single(p => p.Name == reference))
                .Where(target => !isAllowed(source, target))
                .Select(target => $"{source.Name} -> {target.Name}"))
            .ToList();
    }
}
