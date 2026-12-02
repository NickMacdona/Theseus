namespace Theseus.Tests.Architecture;

/// <summary>
/// A project's top level holds its features and its structural folders, as <c>docs/architecture.md</c> lists them, and
/// nothing else. Today's other folders are in LegacyFolders.txt until wave 2 empties them; a folder that has gone must
/// come off the list in the same commit, so the list only shrinks.
/// </summary>
public sealed class FeatureFolderTests
{
    private readonly SourceTree _source = new();
    private readonly ArchitectureDocument _document;

    /// <summary>Reads the document once for the fixture.</summary>
    public FeatureFolderTests()
    {
        _document = new ArchitectureDocument(_source);
    }

    [Test]
    public void EveryTopLevelFolder_IsAFeature_AStructuralFolder_OrListedLegacy()
    {
        HashSet<(string Project, string Folder)> legacy = [.. Legacy()];
        List<string> misplaced = [];

        foreach ((string project, string folder) in TopLevelFolders())
        {
            if (!Allowed(project).Contains(folder) && !legacy.Contains((project, folder)))
            {
                misplaced.Add($"{project}/{folder}");
            }
        }

        Assert.That(misplaced, Is.Empty,
            "Put the code in a feature folder or a structural folder from docs/architecture.md; a new feature needs the owner's decision and the document's list changed in the same commit");
    }

    [Test]
    public void TheLegacyList_NamesOnlyFoldersThatStillExist_AndNoneThatIsAllowed()
    {
        HashSet<(string Project, string Folder)> today = [.. TopLevelFolders()];

        Assert.That(Legacy().Where(entry => !today.Contains(entry) || Allowed(entry.Project).Contains(entry.Folder))
                .Select(entry => $"{entry.Project} | {entry.Folder}"),
            Is.Empty, "Take these off LegacyFolders.txt in the same commit, so the list only shrinks");
    }

    [Test]
    public void TheDocument_OrdersEveryFeatureOnce_AndListsStructuralFoldersForTheLayers()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_document.Levels.Keys, Is.EquivalentTo(_document.Features), "the feature order names exactly the features");
            Assert.That(_document.Features, Is.Unique);
            Assert.That(_document.StructuralFolders.Keys,
                Is.EquivalentTo(new[] { "Model", "ViewModels", "Infrastructure", "Server", "App", "Contracts" }));
        });
    }

    private HashSet<string> Allowed(string project) =>
    [
        .. _document.Features,
        .. _document.StructuralFolders.TryGetValue(project, out IReadOnlySet<string>? structural) ? structural : new HashSet<string>(),
    ];

    private IEnumerable<(string Project, string Folder)> TopLevelFolders() =>
        _source.Projects.SelectMany(project => Directory.GetDirectories(project)
            .Select(folder => Path.GetFileName(folder))
            .Where(folder => folder is not ("bin" or "obj" or "Properties"))
            .Select(folder => (ShortName(project), folder)));

    private IEnumerable<(string Project, string Folder)> Legacy() =>
        File.ReadAllLines(Path.Combine(_source.TestProject("Theseus.Architecture.Tests"), "Architecture", "LegacyFolders.txt"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Select(parts => (parts[0], parts[1]));

    private static string ShortName(string project) => Path.GetFileName(project)["Theseus.".Length..];
}
