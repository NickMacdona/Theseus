namespace Theseus.Tests.Architecture;

/// <summary>Model/Projects keeps each type in the sub-folder for its job, so the feature is not one long list.</summary>
public sealed class ProjectsFolderTests
{
    private static readonly string[] Folders = ["File", "Pieces", "Gates", "Lifecycle", "Checks", "Holdouts", "UseCases", "OverviewReports", "Changes"];

    [Test]
    public void EveryProjectsType_SitsInOneOfItsSubFolders_OrTheRoot()
    {
        string projects = Path.Combine(new SourceTree().Core, "Projects");

        List<string> elsewhere =
        [
            .. Directory.EnumerateFiles(projects, "*.cs", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(projects, path))
                .Where(relative => Path.GetDirectoryName(relative) is { Length: > 0 } folder && !Folders.Contains(folder))
                .Where(relative => !relative.StartsWith("bin", StringComparison.Ordinal) && !relative.StartsWith("obj", StringComparison.Ordinal)),
        ];

        Assert.That(elsewhere, Is.Empty, $"Model/Projects keeps its types in {string.Join(", ", Folders)}");
    }
}
