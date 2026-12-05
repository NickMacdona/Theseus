using Theseus.Model.Projects;
using Theseus.Model.Repos;

namespace Theseus.Tests.Projects;

/// <summary>
/// A card made into a project gets its row's repos and branch from its worktrees: the clone behind each worktree, named by
/// its place under the clones folder, and the branch they are on; never the folder its sessions start in.
/// </summary>
[TestFixture]
public class CardRowGuessTests
{
    private string _root = string.Empty;
    private string _clones = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-card-row-{Guid.NewGuid():N}");
        _clones = Directory.CreateDirectory(Path.Combine(_root, "src")).FullName;
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public void AWorktree_IsNamedByItsClonesPlaceUnderTheClonesFolder_AndGivesItsBranch()
    {
        string clone = Clone(Path.Combine("host", "Team", "IdentityServer"), "main");
        string worktree = Worktree(clone, Path.Combine(_root, "work", "mfa", "IdentityServer"), "user/mandatory-mfa");

        CardRowGuess guess = new CardRowGuess(CardRepos.Read([worktree]), _clones);

        Assert.That(guess, Is.EqualTo(new CardRowGuess("host/Team/IdentityServer", "user/mandatory-mfa")));
    }

    [Test]
    public void ACloneOnItsTrunk_GivesItsPlace_ButNoBranch()
    {
        string clone = Clone(Path.Combine("host", "owner", "api"), "main");

        CardRowGuess guess = new CardRowGuess(CardRepos.Read([clone]), _clones);

        Assert.That(guess, Is.EqualTo(new CardRowGuess("host/owner/api", null)));
    }

    [Test]
    public void ACardWithNoWorktrees_FindsNone_SoTheOwnerIsAsked()
    {
        CardRowGuess guess = new CardRowGuess([], _clones);

        Assert.That(guess.FoundNone, Is.True);
        Assert.That(guess.Branch, Is.Null);
    }

    [Test]
    public void ReposOnDifferentBranches_GiveNoBranch()
    {
        string first = Worktree(Clone(Path.Combine("host", "o", "a"), "main"), Path.Combine(_root, "work", "f", "a"), "user/one");
        string second = Worktree(Clone(Path.Combine("host", "o", "b"), "main"), Path.Combine(_root, "work", "f", "b"), "user/two");

        CardRowGuess guess = new CardRowGuess(CardRepos.Read([first, second]), _clones);

        Assert.That(guess, Is.EqualTo(new CardRowGuess("host/o/a, host/o/b", null)));
    }

    [Test]
    public void ACloneOutsideTheClonesFolder_IsNamedByItsFolder()
    {
        string elsewhere = Directory.CreateDirectory(Path.Combine(_root, "elsewhere", "tool")).FullName;
        Directory.CreateDirectory(Path.Combine(elsewhere, ".git"));
        File.WriteAllText(Path.Combine(elsewhere, ".git", "HEAD"), "ref: refs/heads/main\n");

        Assert.That(new CardRowGuess(CardRepos.Read([elsewhere]), _clones).Repos, Is.EqualTo("tool"));
    }

    [Test]
    public void CloneOf_AWorktree_IsTheCloneWhoseGitFolderHoldsIt()
    {
        string clone = Clone(Path.Combine("host", "owner", "api"), "main");
        string worktree = Worktree(clone, Path.Combine(_root, "work", "x", "api"), "user/x");

        Assert.That(CardRepos.Read([worktree]).Single().ClonePath, Is.EqualTo(clone));
    }

    private string Clone(string relative, string branch)
    {
        string path = Directory.CreateDirectory(Path.Combine(_clones, relative)).FullName;
        string git = Directory.CreateDirectory(Path.Combine(path, ".git")).FullName;
        File.WriteAllText(Path.Combine(git, "HEAD"), $"ref: refs/heads/{branch}\n");

        return path;
    }

    // As git lays a worktree out: its .git file points into the clone's .git/worktrees/<name>, whose commondir leads back.
    private static string Worktree(string clone, string path, string branch)
    {
        Directory.CreateDirectory(path);
        string name = new DirectoryInfo(path).Name + Guid.NewGuid().ToString("N")[..6];
        string gitDirectory = Directory.CreateDirectory(Path.Combine(clone, ".git", "worktrees", name)).FullName;
        File.WriteAllText(Path.Combine(gitDirectory, "HEAD"), $"ref: refs/heads/{branch}\n");
        File.WriteAllText(Path.Combine(gitDirectory, "commondir"), "../..\n");
        File.WriteAllText(Path.Combine(path, ".git"), $"gitdir: {gitDirectory}\n");

        return path;
    }
}
