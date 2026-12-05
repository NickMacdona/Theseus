using System.Xml.Linq;

namespace Theseus.Tests.Architecture;

/// <summary>
/// Each project references only what <c>docs/architecture.md</c>'s table allows, and the App sees Infrastructure and
/// Server only in its composition root. A reference made for build order alone, with no assembly, does not count.
/// </summary>
public sealed class ProjectReferenceTests
{
    private readonly SourceTree _source = new();

    [Test]
    public void EachProject_ReferencesOnlyWhatTheTableAllows()
    {
        ArchitectureDocument document = new(_source);
        List<string> refused = [];

        foreach (string project in _source.Projects)
        {
            string name = ShortName(project);
            IReadOnlySet<string> allowed = document.AllowedReferences.TryGetValue(name, out IReadOnlySet<string>? listed)
                ? listed
                : new HashSet<string>();

            refused.AddRange(References(project).Where(reference => !allowed.Contains(reference)).Select(reference => $"{name} -> {reference}"));
        }

        Assert.That(refused, Is.Empty, "References docs/architecture.md does not allow");
    }

    [Test]
    public void OnlyTheCompositionRoot_UsesInfrastructureOrServer()
    {
        string composition = Path.Combine(_source.App, "Composition") + Path.DirectorySeparatorChar;

        IEnumerable<string> offenders = new ProjectSources(_source.App).Files
            .Where(file => !file.Path.StartsWith(composition, StringComparison.OrdinalIgnoreCase))
            .Where(file => file.Code.Contains("Theseus.Infrastructure", StringComparison.Ordinal)
                           || file.Code.Contains("Theseus.Server", StringComparison.Ordinal))
            .Select(file => file.RelativePath);

        Assert.That(offenders, Is.Empty, "Only App/Composition may see Infrastructure and Server");
    }

    [TestCase("Theseus.Launcher")]
    [TestCase("Theseus.Hook")]
    public void TheApp_PublishesEachHelpersAssemblyBesideItsStarter(string helper)
    {
        XElement? reference = XDocument.Load(Path.Combine(_source.App, "Theseus.App.csproj"))
            .Descendants("ProjectReference")
            .SingleOrDefault(element => ((string)element.Attribute("Include")!).EndsWith($"{helper}.csproj", StringComparison.Ordinal));

        Assert.That(reference, Is.Not.Null, $"App no longer references {helper}");
        Assert.Multiple(() =>
        {
            Assert.That((string?)reference!.Attribute("OutputItemType"), Is.EqualTo("Content"));
            Assert.That((string?)reference.Attribute("CopyToPublishDirectory"), Is.EqualTo("PreserveNewest"));
        });
    }

    private static IEnumerable<string> References(string project) =>
        XDocument.Load(Path.Combine(project, Path.GetFileName(project) + ".csproj"))
            .Descendants("ProjectReference")
            .Where(reference => !string.Equals((string?)reference.Attribute("ReferenceOutputAssembly"), "false", StringComparison.OrdinalIgnoreCase))
            .Select(reference => Path.GetFileNameWithoutExtension(((string)reference.Attribute("Include")!).Replace('\\', '/'))["Theseus.".Length..]);

    private static string ShortName(string project) => Path.GetFileName(project)["Theseus.".Length..];
}
