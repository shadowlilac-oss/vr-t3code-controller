using System.Xml.Linq;
using Xunit;

namespace VrT3Code.Architecture.Tests;

/// <summary>
/// Enforces strict clean architecture layer dependency boundaries across all src/* projects.
/// </summary>
public sealed class LayerDependencyTests
{
    [Fact]
    public void DomainLayerHasZeroProjectOrPackageDependencies()
    {
        string repoRoot = RepositoryStructureFitnessTests.LocateRepoRoot();
        string csproj = Path.Combine(repoRoot, "src", "VrT3Code.Domain", "VrT3Code.Domain.csproj");
        (string[] projects, string[] packages) = ReadReferences(csproj);

        Assert.Empty(projects);
        Assert.Empty(packages);
    }

    [Fact]
    public void PeerInfrastructureLayersRemainDecoupled()
    {
        string repoRoot = RepositoryStructureFitnessTests.LocateRepoRoot();

        AssertAllowedProjectRefs(repoRoot, "VrT3Code.Protocol", new[] { "VrT3Code.Domain" });
        AssertAllowedProjectRefs(repoRoot, "VrT3Code.Audio", new[] { "VrT3Code.Domain" });
        AssertAllowedProjectRefs(repoRoot, "VrT3Code.Rendering", new[] { "VrT3Code.Domain" });
        AssertAllowedProjectRefs(repoRoot, "VrT3Code.VrRuntime", new[] { "VrT3Code.Domain", "VrT3Code.Rendering" });
    }

    private static void AssertAllowedProjectRefs(string repoRoot, string projectName, string[] allowedRefs)
    {
        string csproj = Path.Combine(repoRoot, "src", projectName, $"{projectName}.csproj");
        (string[] actualRefs, _) = ReadReferences(csproj);

        foreach (string actual in actualRefs)
        {
            Assert.Contains(actual, allowedRefs);
        }
    }

    private static (string[] ProjectRefs, string[] PackageRefs) ReadReferences(string csprojPath)
    {
        XDocument doc = XDocument.Load(csprojPath);
        string[] projects = doc.Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")?.Value ?? string.Empty))
            .Where(s => !string.IsNullOrEmpty(s))
            .ToArray();

        string[] packages = doc.Descendants("PackageReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .Where(s => !string.IsNullOrEmpty(s))
            .ToArray();

        return (projects, packages);
    }
}
