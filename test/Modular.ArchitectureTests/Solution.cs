using System.Reflection;
using System.Xml.Linq;

namespace Modular.ArchitectureTests;

internal sealed record SourceProject(string Name, string Folder, IReadOnlyList<string> References)
{
    public bool IsModule => Folder is not ("Common" or "Modular.WebApi" or "modular-monolith.AppHost" or "modular-monolith.ServiceDefaults");

    public bool IsContracts => Name.EndsWith(".IntegrationEvents", StringComparison.Ordinal);
}

internal static class Solution
{
    public static string Root { get; } = FindRoot();

    public static IReadOnlyList<SourceProject> Projects { get; } = Directory
        .EnumerateFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories)
        .Select(Load)
        .ToList();

    public static IReadOnlyList<string> Modules { get; } = Projects
        .Where(p => p.IsModule)
        .Select(p => p.Folder)
        .Distinct()
        .Order()
        .ToList();

    public static IReadOnlyList<Assembly> Assemblies(Func<SourceProject, bool> predicate) => Projects
        .Where(predicate)
        .Select(p => Assembly.Load(p.Name))
        .ToList();

    private static SourceProject Load(string path)
    {
        string folder = Path.GetRelativePath(Path.Combine(Root, "src"), path)
            .Split(Path.DirectorySeparatorChar)[0];

        List<string> references = XDocument.Load(path)
            .Descendants()
            .Where(e => e.Name.LocalName == "ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();

        return new SourceProject(Path.GetFileNameWithoutExtension(path), folder, references);
    }

    private static string FindRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "modular-monolith.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("modular-monolith.sln was not found.");
    }
}
