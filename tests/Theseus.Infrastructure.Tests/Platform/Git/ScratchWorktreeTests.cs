using Theseus.Model.Domain;
using Theseus.Model.Launching;
using Theseus.Infrastructure.Platform.Git;
using Theseus.Model.Worktrees;
using Theseus.Tests.Projects;

namespace Theseus.Tests.Worktrees;

[TestFixture]
public class ScratchWorktreeTests
{
    private ScratchRepos _repos = null!;
    private ScratchFolders _folders = null!;

    [SetUp]
    public void SetUp()
    {
        _repos = new ScratchRepos();
        _folders = new ScratchFolders(Path.Combine(_repos.Root, "Theseus-scratch"));
    }

    [TearDown]
    public void TearDown() => _repos.Dispose();

    [Test]
    public void AScratchWorktree_IsMadeFromTheStepsCode_AndRemovedWithWhatGitRecordsOfIt()
    {
        string clone = _repos.Repo("app");
        ScratchWorktree scratch = new ScratchWorktree(_repos.Git, _folders);

        Assert.That(scratch.Make("builder", clone), Is.Null);
        Assert.That(File.Exists(Path.Combine(_folders.For("builder"), "readme.txt")), Is.True);

        scratch.Remove("builder");

        Assert.Multiple(() =>
        {
            Assert.That(scratch.Exists("builder"), Is.False);
            Assert.That(_repos.Must(clone, "worktree", "list", "--porcelain").Output, Does.Not.Contain("builder"));
        });
    }

    [Test]
    public void AScratchWorktreeLeftHalfMade_IsStillRemoved()
    {
        Directory.CreateDirectory(Path.Combine(_folders.For("builder"), "src"));
        File.WriteAllText(Path.Combine(_folders.For("builder"), "src", "Login.cs"), "code");
        File.SetAttributes(Path.Combine(_folders.For("builder"), "src", "Login.cs"), FileAttributes.ReadOnly);

        new ScratchWorktree(_repos.Git, _folders).Remove("builder");

        Assert.That(Directory.Exists(_folders.For("builder")), Is.False);
    }

    [Test]
    public void RemoveAllBut_KeepsOnlyTheWorktreesNamed_AndTheFolderGoesWhenEmpty()
    {
        string clone = _repos.Repo("app");
        ScratchWorktree scratch = new ScratchWorktree(_repos.Git, _folders);
        scratch.Make("ended", clone);
        scratch.Make("underway", clone);

        scratch.RemoveAllBut(builder => builder == "underway");
        Assert.That(scratch.Builders(), Is.EqualTo(new[] { "underway" }));

        scratch.RemoveAllBut(_ => false);
        Assert.That(Directory.Exists(_folders.Folder), Is.False);
    }

    [Test]
    public void TheSourceOfAScratchWorktree_IsTheStepsOwnWorktree_NotItsNotesFolderOrAPrimaryClone()
    {
        string clone = _repos.Repo("app");
        string worktree = Path.Combine(_repos.Worktrees, "feature", "app");
        _repos.Must(clone, "worktree", "add", "-b", "feature", worktree);
        Workstream builder = ProjectCards.Card("builder") with { WorkingDirectory = clone, AddDirectories = [_repos.Root, worktree] };

        Assert.That(new ScratchWorktree(_repos.Git, _folders).SourceOf(builder), Is.EqualTo(worktree));
    }

    [Test]
    public void AStepWithNoWorktreeOfItsOwn_HasNoSourceForAScratchWorktree()
    {
        string clone = _repos.Repo("app");

        Assert.That(new ScratchWorktree(_repos.Git, _folders).SourceOf(ProjectCards.Card("builder") with { WorkingDirectory = clone }),
            Is.Null);
    }
}
