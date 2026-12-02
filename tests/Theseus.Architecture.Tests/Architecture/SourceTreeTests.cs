using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// Tests find the repository through <see cref="SourceTree"/> alone, so that renaming or splitting a project changes
/// one file rather than every test that reads source.
/// </summary>
public sealed partial class SourceTreeTests
{
    /// <summary>Tests whose project-like folder names are invented paths in a temporary folder, not this repository's.</summary>
    private static readonly string[] InventedPaths = ["tests/Theseus.App.Tests/Links/HoldoutLocationTests.cs"];

    private readonly SourceTree _source = new();

    [Test]
    public void TheTree_IsFoundAboveTheTestAssembly_WithEveryProject()
    {
        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(Path.Combine(_source.Root, "Theseus.slnx")), Is.True);
            Assert.That(_source.Projects, Does.Contain(_source.App).And.Contain(_source.Core).And.Contain(_source.Hook).And.Contain(_source.Launcher));
            Assert.That(File.Exists(_source.AppProjectFile), Is.True);
        });
    }

    [Test]
    public void NoOtherTest_NamesAProjectFolder_OrClimbsFromItsOwnFile()
    {
        IEnumerable<string> offenders = _source.TestProjects.SelectMany(project => new ProjectSources(project).Files)
            .Where(file => Path.GetFileName(file.Path) != nameof(SourceTree) + ".cs" && !InventedPaths.Contains(file.RelativePath))
            .Where(file => ProjectFolder().IsMatch(file.Code) || Climb().IsMatch(file.Code))
            .Select(file => file.RelativePath);

        Assert.That(offenders, Is.Empty, "Find the repository through SourceTree");
    }

    [GeneratedRegex(@"""src""\s*,\s*""Theseus\.\w+""|src[\\/]+Theseus\.\w+[\\/]")]
    private static partial Regex ProjectFolder();

    [GeneratedRegex(@"CallerFilePath[^\r\n]*\r?\n[^\r\n]*""\.\.""|GetDirectoryName\(\w+\)!\s*,\s*""\.\.""")]
    private static partial Regex Climb();
}
