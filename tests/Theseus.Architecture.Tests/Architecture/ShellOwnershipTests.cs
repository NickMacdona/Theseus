using System.Diagnostics;

namespace Theseus.Tests.Architecture;

/// <summary>
/// Each shell partial is changed only by the branch that owns its feature, as <c>docs/shell-shared-fields.md</c> lists,
/// so wave-2 workstreams cut the shell apart without editing each other's files.
/// </summary>
public sealed class ShellOwnershipTests
{
    private const string Primary = "nigel/theseus";
    private readonly SourceTree _source = new();

    [Test]
    public void EveryShellFile_IsInThePartialsTable_AndEveryRowIsAFile()
    {
        string folder = Path.Combine(_source.App, "ViewModels");
        IEnumerable<string> files = Directory.GetFiles(folder, "ShellViewModel*.cs").Select(Path.GetFileName)!;

        Assert.That(Document().Partials.Keys, Is.EquivalentTo(files));
    }

    [Test]
    public void EveryPartial_BelongsToAFeature_OrToTheSharedFile()
    {
        HashSet<string> features = [.. new ArchitectureDocument(_source).Features, ShellOwnership.Shared, "Frame"];

        Assert.That(Document().Partials.Values.Where(feature => !features.Contains(feature)), Is.Empty);
    }

    [Test]
    public void ABranch_ChangingAPartialOfAFeatureItDoesNotOwn_IsABreach()
    {
        ShellOwnership ownership = Owning("nigel/board-lane", "Board");

        IReadOnlyList<string> breaches = ownership.Breaches("nigel/board-lane",
            [new ShellFileChange("ShellViewModel.Board.cs", 3, 1), new ShellFileChange("ShellViewModel.Sessions.cs", 1, 0)]);

        Assert.That(breaches, Is.EqualTo(new[] { "ShellViewModel.Sessions.cs belongs to Sessions, which nigel/board-lane does not own" }));
    }

    [Test]
    public void ABranch_NotListed_OwnsNoPartial()
    {
        IReadOnlyList<string> breaches = Owning("nigel/board-lane", "Board")
            .Breaches("nigel/somebody-else", [new ShellFileChange("ShellViewModel.Board.cs", 1, 0)]);

        Assert.That(breaches, Has.Count.EqualTo(1));
    }

    [Test]
    public void TheSharedFile_MayLoseLines_ButGainsNoneFromABranchThatDoesNotOwnIt()
    {
        ShellOwnership ownership = Owning("nigel/board-lane", "Board");

        Assert.Multiple(() =>
        {
            Assert.That(ownership.Breaches("nigel/board-lane", [new ShellFileChange("ShellViewModel.cs", 0, 4)]), Is.Empty);
            Assert.That(ownership.Breaches("nigel/board-lane", [new ShellFileChange("ShellViewModel.cs", 1, 4)]), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ThisBranch_ChangesOnlyTheShellPartialsItOwns()
    {
        string? branch = Environment.GetEnvironmentVariable("THESEUS_BRANCH")
                         ?? NonEmpty(Environment.GetEnvironmentVariable("GITHUB_HEAD_REF"))
                         ?? Git("rev-parse", "--abbrev-ref", "HEAD");

        if (branch is null or "HEAD" or "main" or Primary)
        {
            Assert.Ignore($"Checked on a working branch only; this is {branch ?? "not a git checkout"}");
        }

        string? baseCommit = Git("merge-base", "HEAD", $"origin/{Primary}");

        if (baseCommit is null)
        {
            Assert.Ignore($"origin/{Primary} is not fetched here, so there is nothing to compare with");
        }

        string relative = Path.GetRelativePath(_source.Root, Path.Combine(_source.App, "ViewModels")).Replace('\\', '/');
        List<ShellFileChange> changes = [];

        foreach (string line in (Git("diff", "--numstat", baseCommit, "--", $"{relative}/ShellViewModel*.cs") ?? string.Empty)
                     .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] cells = line.Split('\t');
            changes.Add(new ShellFileChange(Path.GetFileName(cells[2]), int.Parse(cells[0]), int.Parse(cells[1])));
        }

        Assert.That(Document().Breaches(branch, changes), Is.Empty,
            "A branch changes only the shell partials docs/shell-shared-fields.md says it owns");
    }

    private ShellOwnership Document() =>
        new(File.ReadAllText(Path.Combine(_source.Root, "docs", "shell-shared-fields.md")));

    private ShellOwnership Owning(string branch, string feature)
    {
        string table = string.Join('\n', Document().Partials.Select(row => $"| {row.Key} | {row.Value} |"));

        return new ShellOwnership(
            $"<!-- partials: -->\n| File | Feature |\n|---|---|\n{table}\n<!-- /partials -->\n" +
            $"<!-- branches: -->\n| Branch | Features |\n|---|---|\n| {branch} | {feature} |\n<!-- /branches -->");
    }

    private static string? NonEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private string? Git(params string[] arguments)
    {
        ProcessStartInfo start = new("git") { WorkingDirectory = _source.Root, RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process git = Process.Start(start)!;
            string output = git.StandardOutput.ReadToEnd();
            git.WaitForExit();

            return git.ExitCode == 0 ? NonEmpty(output.Trim()) : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
