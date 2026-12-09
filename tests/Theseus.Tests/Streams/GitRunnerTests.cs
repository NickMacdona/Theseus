using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

[TestFixture]
public class GitRunnerTests
{
    private GitSandbox _git = null!;

    [SetUp]
    public void SetUp() => _git = new GitSandbox();

    [TearDown]
    public void TearDown() => _git?.Dispose();

    [Test]
    public async Task StatusAsync_IsCleanInAFreshClone()
    {
        string clone = _git.CreateRepo("sample-repo");

        WorktreeStatus status = await _git.Runner.StatusAsync(clone, CancellationToken.None);

        Assert.That(status.IsClean, Is.True);
    }

    [Test]
    public async Task StatusAsync_CountsChangedAndUntrackedFiles()
    {
        string clone = _git.CreateRepo("sample-repo");
        File.WriteAllText(Path.Combine(clone, "readme.txt"), "changed");
        File.WriteAllText(Path.Combine(clone, "new-one.txt"), "new");
        File.WriteAllText(Path.Combine(clone, "new-two.txt"), "new");

        WorktreeStatus status = await _git.Runner.StatusAsync(clone, CancellationToken.None);

        Assert.That(status, Is.EqualTo(new WorktreeStatus(1, 2)));
    }

    [Test]
    public async Task AheadBehindAsync_CountsCommitsEitherSideOfTheUpstream()
    {
        string clone = _git.CreateRepo("sample-repo");
        string elsewhere = _git.Elsewhere("sample-repo");
        _git.Commit(elsewhere, "theirs.txt", "theirs");
        _git.Git(elsewhere, "push", "origin", "main");
        _git.Git(clone, "fetch", "origin");
        _git.Commit(clone, "mine-one.txt", "mine");
        _git.Commit(clone, "mine-two.txt", "mine");

        AheadBehind? counts = await _git.Runner.AheadBehindAsync(clone, CancellationToken.None);

        Assert.That(counts, Is.EqualTo(new AheadBehind(2, 1)));
    }

    [Test]
    public async Task AheadBehindAsync_IsNullForABranchWithNoUpstream()
    {
        string clone = _git.CreateRepo("sample-repo");
        _git.Git(clone, "switch", "-c", "sample/local-only");

        Assert.That(await _git.Runner.AheadBehindAsync(clone, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task CurrentBranchAsync_NamesTheBranchAndIsNullWhenDetached()
    {
        string clone = _git.CreateRepo("sample-repo");

        Assert.That(await _git.Runner.CurrentBranchAsync(clone, CancellationToken.None), Is.EqualTo("main"));

        _git.Git(clone, "switch", "--detach", "HEAD");

        Assert.That(await _git.Runner.CurrentBranchAsync(clone, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task RemoteUrlAsync_IsTheOriginOfTheClone()
    {
        string clone = _git.CreateRepo("sample-repo");

        Assert.That(await _git.Runner.RemoteUrlAsync(clone, CancellationToken.None), Is.EqualTo(_git.OriginOf("sample-repo")));
    }

    [Test]
    public async Task DefaultTrunkAsync_IsTheFirstNameTheRemoteHas()
    {
        string clone = _git.CreateRepo("sample-repo");

        Assert.That(await _git.Runner.DefaultTrunkAsync(clone, ["trunk", "main", "master"], CancellationToken.None), Is.EqualTo("main"));
        Assert.That(await _git.Runner.DefaultTrunkAsync(clone, ["trunk", "master"], CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task ListWorktreesAsync_ListsTheCloneAndEachWorktreeOnItsBranch()
    {
        string clone = _git.CreateRepo("sample-repo");
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        await _git.Runner.AddWorktreeAsync(clone, worktree, new WorktreeStart.NewFromTrunk("sample/listed", "main"), CancellationToken.None);

        IReadOnlyList<WorktreeEntry> entries = await _git.Runner.ListWorktreesAsync(clone, CancellationToken.None);

        Assert.That(entries.Select(entry => (entry.Path, entry.Branch, entry.IsMain)), Is.EqualTo(new[]
        {
            (clone, (string?)"main", true),
            (worktree, (string?)"sample/listed", false),
        }));
    }

    [Test]
    public async Task RemoveWorktreeAsync_RemovesACleanWorktreeAndKeepsItsBranch()
    {
        string clone = _git.CreateRepo("sample-repo");
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        await _git.Runner.AddWorktreeAsync(clone, worktree, new WorktreeStart.NewFromTrunk("sample/kept", "main"), CancellationToken.None);
        string tip = _git.Commit(worktree, "work.txt", "committed work");

        await _git.Runner.RemoveWorktreeAsync(clone, worktree, CancellationToken.None);

        Assert.That(Directory.Exists(worktree), Is.False);
        Assert.That(await _git.Runner.BranchExistsLocallyAsync(clone, "sample/kept", CancellationToken.None), Is.True);
        Assert.That(_git.Head(clone, "sample/kept"), Is.EqualTo(tip), "every commit stays on the branch");
    }

    [Test]
    public async Task RemoveWorktreeAsync_IsRefusedByGitForAWorktreeWithUncommittedWorkWhichStays()
    {
        string clone = _git.CreateRepo("sample-repo");
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        await _git.Runner.AddWorktreeAsync(clone, worktree, new WorktreeStart.NewFromTrunk("sample/dirty", "main"), CancellationToken.None);
        File.WriteAllText(Path.Combine(worktree, "unsaved.txt"), "work in progress");

        GitCommandException refused = Assert.ThrowsAsync<GitCommandException>(() =>
            _git.Runner.RemoveWorktreeAsync(clone, worktree, CancellationToken.None))!;

        Assert.That(refused.Message, Does.Contain("untracked"));
        Assert.That(File.ReadAllText(Path.Combine(worktree, "unsaved.txt")), Is.EqualTo("work in progress"));
    }

    [Test]
    public async Task CloneOfAsync_FindsTheCloneAWorktreeBelongsTo()
    {
        string clone = _git.CreateRepo("sample-repo");
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        await _git.Runner.AddWorktreeAsync(clone, worktree, new WorktreeStart.NewFromTrunk("sample/owned", "main"), CancellationToken.None);

        Assert.That(StreamPaths.Same(await _git.Runner.CloneOfAsync(worktree, CancellationToken.None), clone), Is.True);
    }

    [Test]
    public void AnyCommand_ReportsGitThatCannotBeStarted()
    {
        GitRunner runner = new(Path.Combine(_git.Root, "no-such-git.exe"));

        Assert.ThrowsAsync<GitNotFoundException>(() => runner.StatusAsync(_git.Root, CancellationToken.None));
    }

    [Test]
    public void GitLocator_FindsNothingOnAPathWithoutGit()
    {
        Assert.That(GitLocator.Find(_git.Root), Is.Null);
        Assert.That(GitLocator.Find(null), Is.Null);
    }
}
