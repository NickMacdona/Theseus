using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

[TestFixture]
public class WorktreePreparerTests
{
    private static readonly IReadOnlyList<string> Trunks = ["main", "master", "trunk"];

    private GitSandbox _git = null!;
    private WorktreePreparer _preparer = null!;
    private string _clone = string.Empty;
    private string _worktree = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _git = new GitSandbox();
        _preparer = new WorktreePreparer(_git.Runner);
        _clone = _git.CreateRepo("sample-repo");
        _worktree = StreamPaths.Worktree(_git.Worktrees, "sample-card", "sample-repo");
    }

    [TearDown]
    public void TearDown() => _git?.Dispose();

    [Test]
    public async Task PrepareAsync_UsesAWorktreeAlreadyThereOnTheRightBranchAsItIs()
    {
        await PrepareAsync("sample/card");
        File.WriteAllText(Path.Combine(_worktree, "unsaved.txt"), "work in progress");

        PreparedWorktree again = await PrepareAsync("sample/card");

        Assert.That(again.Origin, Is.EqualTo(WorktreeOrigin.AlreadyThere));
        Assert.That(File.ReadAllText(Path.Combine(_worktree, "unsaved.txt")), Is.EqualTo("work in progress"));
    }

    [Test]
    public async Task PrepareAsync_RefusesAWorktreeOnAnotherBranchNamingBothAndLeavesItAlone()
    {
        await PrepareAsync("sample/card");
        _git.Git(_worktree, "switch", "-c", "sample/someone-else");
        File.WriteAllText(Path.Combine(_worktree, "unsaved.txt"), "their work");

        StreamRefusedException refused = Assert.ThrowsAsync<StreamRefusedException>(() => PrepareAsync("sample/card"))!;

        Assert.That(refused.Message, Does.Contain(_worktree).And.Contain("sample/someone-else").And.Contain("sample/card"));
        Assert.That(_git.CurrentBranch(_worktree), Is.EqualTo("sample/someone-else"));
        Assert.That(File.ReadAllText(Path.Combine(_worktree, "unsaved.txt")), Is.EqualTo("their work"));
    }

    [Test]
    public async Task PrepareAsync_ChecksOutABranchThatExistsLocally()
    {
        _git.Git(_clone, "branch", "sample/local");
        string tip = _git.Head(_clone, "sample/local");

        PreparedWorktree prepared = await PrepareAsync("sample/local");

        Assert.That(prepared.Origin, Is.EqualTo(WorktreeOrigin.LocalBranch));
        Assert.That(_git.CurrentBranch(_worktree), Is.EqualTo("sample/local"));
        Assert.That(_git.Head(_worktree), Is.EqualTo(tip));
    }

    [Test]
    public async Task PrepareAsync_TracksABranchThatIsOnlyOnTheRemote()
    {
        string elsewhere = _git.Elsewhere("sample-repo");
        _git.Git(elsewhere, "switch", "-c", "sample/remote-only");
        string tip = _git.Commit(elsewhere, "theirs.txt", "theirs");
        _git.Git(elsewhere, "push", "origin", "sample/remote-only");
        _git.Git(_clone, "fetch", "origin");

        PreparedWorktree prepared = await PrepareAsync("sample/remote-only");

        Assert.That(prepared.Origin, Is.EqualTo(WorktreeOrigin.RemoteBranch));
        Assert.That(_git.Head(_worktree), Is.EqualTo(tip));
        Assert.That(_git.Git(_worktree, "rev-parse", "--abbrev-ref", "@{upstream}").Trim(), Is.EqualTo("origin/sample/remote-only"));
    }

    [Test]
    public async Task PrepareAsync_MakesANewBranchFromTheTrunkAsFetchedNotAsLastSeen()
    {
        string elsewhere = _git.Elsewhere("sample-repo");
        string newest = _git.Commit(elsewhere, "later.txt", "a later commit on the trunk");
        _git.Git(elsewhere, "push", "origin", "main");

        PreparedWorktree prepared = await PrepareAsync("sample/new");

        Assert.That(prepared.Origin, Is.EqualTo(WorktreeOrigin.NewFromTrunk));
        Assert.That(prepared.Trunk, Is.EqualTo("main"));
        Assert.That(_git.CurrentBranch(_worktree), Is.EqualTo("sample/new"));
        Assert.That(_git.Head(_worktree), Is.EqualTo(newest), "the trunk was fetched before branching");
        Assert.That(_git.TryGit(_worktree, "rev-parse", "--abbrev-ref", "@{upstream}").Exit, Is.Not.Zero,
            "a new branch does not track the trunk");
    }

    [Test]
    public void PrepareAsync_RefusesANewBranchWhenTheTrunkCannotBeFetched()
    {
        _git.Git(_clone, "remote", "set-url", "origin", Path.Combine(_git.Root, "missing-origin.git"));

        StreamRefusedException refused = Assert.ThrowsAsync<StreamRefusedException>(() => PrepareAsync("sample/new"))!;

        Assert.That(refused.Message, Does.Contain("could not be fetched"));
        Assert.That(Directory.Exists(_worktree), Is.False);
        Assert.That(_git.TryGit(_clone, "show-ref", "--verify", "--quiet", "refs/heads/sample/new").Exit, Is.Not.Zero,
            "no branch was made from the stale trunk");
    }

    [Test]
    public async Task PrepareAsync_RefusesABranchCheckedOutInAnotherWorktreeAndNamesWhere()
    {
        string other = StreamPaths.Worktree(_git.Worktrees, "other-card", "sample-repo");
        await _preparer.PrepareAsync(_clone, "sample-repo", other, "sample/shared", Trunks, CancellationToken.None);

        StreamRefusedException refused = Assert.ThrowsAsync<StreamRefusedException>(() => PrepareAsync("sample/shared"))!;

        Assert.That(refused.Message, Does.Contain(other));
        Assert.That(Directory.Exists(_worktree), Is.False);
    }

    [Test]
    public void PrepareAsync_RefusesAnInvalidBranchName()
    {
        Assert.ThrowsAsync<StreamRefusedException>(() => PrepareAsync("sample..bad"));
    }

    [Test]
    public void PrepareAsync_RefusesAFolderInThePlaceThatIsNotAWorktree()
    {
        Directory.CreateDirectory(_worktree);
        File.WriteAllText(Path.Combine(_worktree, "notes.txt"), "kept");

        Assert.ThrowsAsync<StreamRefusedException>(() => PrepareAsync("sample/card"));
        Assert.That(File.ReadAllText(Path.Combine(_worktree, "notes.txt")), Is.EqualTo("kept"));
    }

    private Task<PreparedWorktree> PrepareAsync(string branch) =>
        _preparer.PrepareAsync(_clone, "sample-repo", _worktree, branch, Trunks, CancellationToken.None);
}
