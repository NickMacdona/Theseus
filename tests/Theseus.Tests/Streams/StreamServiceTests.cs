using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

[TestFixture]
public class StreamServiceTests
{
    private GitSandbox _git = null!;
    private CardDataStore _data = null!;
    private CardLog _log = null!;
    private StreamService _service = null!;
    private string _shared = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _git = new GitSandbox();
        string cards = Path.Combine(_git.Root, "cards");
        _data = new CardDataStore(cards);
        _log = new CardLog(cards);
        _shared = Path.Combine(_git.Root, "shared-folder");
        Directory.CreateDirectory(_shared);
        _git.CreateRepo("sample-repo");
        _git.CreateRepo("other-repo");

        StreamSetup.Ready setup = new(_git.Worktrees, _git.Clones, "sample/", ["main"], _git.Executable);
        _service = new StreamService(setup, _git.Runner, _data, _log, new StreamBook(), () => DateTimeOffset.UnixEpoch);
        _service.Book.SetStreams(new Dictionary<string, CardStream>());
    }

    [TearDown]
    public void TearDown() => _git?.Dispose();

    [Test]
    public async Task ClonesAsync_ListsTheFoldersThatHoldAGitRepository()
    {
        Directory.CreateDirectory(Path.Combine(_git.Clones, "not-a-repo"));

        IReadOnlyList<CloneInfo> clones = await _service.ClonesAsync(CancellationToken.None);

        Assert.That(clones.Select(clone => clone.Name), Is.EqualTo(new[] { "other-repo", "sample-repo" }));
    }

    [Test]
    public async Task SaveAsync_RecordsTheStreamMakesEveryWorktreeAndLogsEach()
    {
        Workstream card = Card("sample-card", lastSession: null);

        PrepareOutcome outcome = await _service.SaveAsync(card, "sample/sample-card", ["sample-repo", "other-repo"], CancellationToken.None);

        CardStream stored = (await _data.ReadAsync<CardStream>("sample-card", CardStream.Section, CancellationToken.None))!;
        List<CardLogEntry> log = await ReadLogAsync("sample-card");

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Problems, Is.Empty);
            Assert.That(stored.Branch, Is.EqualTo("sample/sample-card"));
            Assert.That(stored.Repos.Select(repo => (repo.Name, repo.RemoteUrl, repo.Worktree)), Is.EqualTo(new[]
            {
                ("sample-repo", (string?)_git.OriginOf("sample-repo"), Path.Combine(_git.Worktrees, "sample-card", "sample-repo")),
                ("other-repo", (string?)_git.OriginOf("other-repo"), Path.Combine(_git.Worktrees, "sample-card", "other-repo")),
            }));
            Assert.That(_git.CurrentBranch(stored.Repos[0].Worktree), Is.EqualTo("sample/sample-card"));
            Assert.That(_git.CurrentBranch(stored.Repos[1].Worktree), Is.EqualTo("sample/sample-card"));
            Assert.That(log.Select(entry => entry.Kind), Is.EqualTo(new[] { StreamService.MadeKind, StreamService.MadeKind }));
            Assert.That(_service.Book.State(stored.Repos[0].Worktree)!.Branch, Is.EqualTo("sample/sample-card"));
        });
    }

    [Test]
    public async Task SaveAsync_StartsANewCardsSessionsInItsFirstWorktreeWhenItsFolderIsShared()
    {
        Workstream card = Card("sample-card", lastSession: null);
        _service.Book.SetCards([card, Card("other-card", lastSession: null)]);

        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);

        Assert.That(_service.Book.Stream("sample-card")!.WorkingDirectory,
            Is.EqualTo(Path.Combine(_git.Worktrees, "sample-card", "sample-repo")));
    }

    [Test]
    public async Task SaveAsync_NeverMovesTheSessionsOfACardThatAlreadyHasOne()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        _service.Book.SetCards([card, Card("other-card", lastSession: null)]);

        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);

        Assert.That(_service.Book.Stream("sample-card")!.WorkingDirectory, Is.Null);
    }

    [Test]
    public async Task SaveAsync_LeavesANewCardInAFolderOfItsOwn()
    {
        string own = Path.Combine(_git.Root, "own-folder");
        Workstream card = Card("sample-card", lastSession: null) with { WorkingDirectory = own };
        _service.Book.SetCards([card, Card("other-card", lastSession: null)]);

        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);

        Assert.That(_service.Book.Stream("sample-card")!.WorkingDirectory, Is.Null);
    }

    [Test]
    public async Task SaveAsync_RefusesToRenameTheBranchOnceAWorktreeExists()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        await _service.SaveAsync(card, "sample/first", ["sample-repo"], CancellationToken.None);

        Assert.ThrowsAsync<StreamRefusedException>(() => _service.SaveAsync(card, "sample/second", ["sample-repo"], CancellationToken.None));
        Assert.That(_service.Book.Stream("sample-card")!.Branch, Is.EqualTo("sample/first"));
    }

    [Test]
    public async Task RemoveAsync_RemovesACleanWorktreeKeepsItsBranchAndDropsItFromTheStream()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        _service.Book.SetCards([card]);
        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo", "other-repo"], CancellationToken.None);
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        string tip = _git.Commit(worktree, "work.txt", "committed");

        RemovalOutcome outcome = await _service.RemoveAsync("sample-card", [worktree], CancellationToken.None);

        CardStream stored = (await _data.ReadAsync<CardStream>("sample-card", CardStream.Section, CancellationToken.None))!;
        List<CardLogEntry> log = await ReadLogAsync("sample-card");

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Removed, Is.EqualTo(new[] { worktree }));
            Assert.That(Directory.Exists(worktree), Is.False);
            Assert.That(_git.Head(Path.Combine(_git.Clones, "sample-repo"), "sample/sample-card"), Is.EqualTo(tip));
            Assert.That(stored.Repos.Select(repo => repo.Name), Is.EqualTo(new[] { "other-repo" }));
            Assert.That(log.Last().Kind, Is.EqualTo(StreamService.RemovedKind));
        });
    }

    [Test]
    public async Task RemoveAsync_KeepsAWorktreeWithUncommittedWorkAndSaysWhy()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        _service.Book.SetCards([card]);
        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        File.WriteAllText(Path.Combine(worktree, "unsaved.txt"), "work in progress");

        IReadOnlyList<RemovalCandidate> candidates = await _service.RemovalCandidatesAsync("sample-card", CancellationToken.None);
        RemovalOutcome outcome = await _service.RemoveAsync("sample-card", [worktree], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(candidates.Single().CanRemove, Is.False);
            Assert.That(candidates.Single().Reason, Does.Contain("1 untracked"));
            Assert.That(outcome.Removed, Is.Empty);
            Assert.That(outcome.Kept.Single(), Does.Contain(worktree));
            Assert.That(File.ReadAllText(Path.Combine(worktree, "unsaved.txt")), Is.EqualTo("work in progress"));
            Assert.That(_service.Book.Stream("sample-card")!.Repos, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task RemoveAsync_KeepsAWorktreeAnotherCardAlsoListsAndNamesThatCard()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        Workstream other = Card("other-card", lastSession: "11111111-2222-4333-8444-555566668888");
        _service.Book.SetCards([card, other]);
        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");
        CardStream sharing = new("sample/sample-card", [new StreamRepo("sample-repo", null, worktree)]);
        await _data.WriteAsync("other-card", CardStream.Section, sharing, CancellationToken.None);
        await _service.LoadStreamsAsync(CancellationToken.None);

        IReadOnlyList<RemovalCandidate> candidates = await _service.RemovalCandidatesAsync("sample-card", CancellationToken.None);
        RemovalOutcome outcome = await _service.RemoveAsync("sample-card", [worktree], CancellationToken.None);

        Assert.That(candidates.Single().Reason, Does.Contain("other-card"));
        Assert.That(outcome.Kept.Single(), Does.Contain("other-card"));
        Assert.That(Directory.Exists(worktree), Is.True);
    }

    [Test]
    public async Task RemoveAsync_KeepsTheWorktreeTheCardsSessionsStartIn()
    {
        Workstream card = Card("sample-card", lastSession: null);
        _service.Book.SetCards([card, Card("other-card", lastSession: null)]);
        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);
        string worktree = Path.Combine(_git.Worktrees, "sample-card", "sample-repo");

        RemovalOutcome outcome = await _service.RemoveAsync("sample-card", [worktree], CancellationToken.None);

        Assert.That(outcome.Kept.Single(), Does.Contain("sessions start in it"));
        Assert.That(Directory.Exists(worktree), Is.True);
    }

    [Test]
    public async Task OrphansAsync_ListsTheWorktreesOfAnArchivedCardAndOfACardNoLongerOnTheBoard()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        Workstream gone = Card("gone-card", lastSession: "11111111-2222-4333-8444-555566668888");
        _service.Book.SetCards([card, gone]);
        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);
        await _service.SaveAsync(gone, "sample/gone-card", ["other-repo"], CancellationToken.None);

        _service.Book.SetCards([card with { IsArchived = true }]);
        IReadOnlyList<OrphanWorktree> orphans = await _service.OrphansAsync(CancellationToken.None);

        Assert.That(orphans.Select(orphan => (orphan.CardKey, orphan.Repo)), Is.EquivalentTo(new[]
        {
            ("sample-card", "sample-repo"),
            ("gone-card", "other-repo"),
        }));
        Assert.That(orphans.Single(orphan => orphan.CardKey == "sample-card").Why, Does.Contain("archived"));
        Assert.That(Directory.Exists(orphans[0].Path), Is.True, "listing removes nothing");
    }

    [Test]
    public async Task RemoveOrphansAsync_RemovesACleanOrphanAndDropsItFromItsArchivedCard()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        _service.Book.SetCards([card]);
        await _service.SaveAsync(card, "sample/sample-card", ["sample-repo"], CancellationToken.None);
        _service.Book.SetCards([card with { IsArchived = true }]);
        IReadOnlyList<OrphanWorktree> orphans = await _service.OrphansAsync(CancellationToken.None);

        RemovalOutcome outcome = await _service.RemoveOrphansAsync(orphans, CancellationToken.None);

        Assert.That(outcome.Removed, Has.Count.EqualTo(1));
        Assert.That(Directory.Exists(orphans[0].Path), Is.False);
        Assert.That(_service.Book.Stream("sample-card")!.Repos, Is.Empty);
        Assert.That(_git.TryGit(Path.Combine(_git.Clones, "sample-repo"), "show-ref", "--verify", "--quiet", "refs/heads/sample/sample-card").Exit,
            Is.Zero, "the branch stays");
    }

    [Test]
    public async Task ReadStatesAsync_ReportsAWorktreeThatIsNotThereAsNotMade()
    {
        IReadOnlyList<WorktreeState> states = await _service.ReadStatesAsync([Path.Combine(_git.Worktrees, "nobody", "nothing")], CancellationToken.None);

        Assert.That(states.Single().Exists, Is.False);
        Assert.That(states.Single().Describe(), Is.EqualTo("not made"));
    }

    [Test]
    public async Task SectionSave_ShowsARefusalInlineAndWritesNothing()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        _service.Book.SetCards([card]);
        Theseus.App.Features.Stream.StreamSectionViewModel section = new(_service, new KeyHolder(), () => "sample-card", new NoRefresh());
        await section.LoadAsync(CancellationToken.None);
        section.Repos.Single(repo => repo.Name == "sample-repo").IsChosen = true;
        section.Branch = "sample..not-a-branch";

        await section.SaveCommand.RunAsync();

        Assert.That(section.Error, Does.Contain("not a valid branch name"));
        Assert.That(await _data.ReadAsync<CardStream>("sample-card", CardStream.Section, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task SectionSave_MakesTheWorktreesAndFixesTheBranch()
    {
        Workstream card = Card("sample-card", lastSession: "11111111-2222-4333-8444-555566667777");
        _service.Book.SetCards([card]);
        Theseus.App.Features.Stream.StreamSectionViewModel section = new(_service, new KeyHolder(), () => "sample-card", new NoRefresh());
        await section.LoadAsync(CancellationToken.None);
        section.Repos.Single(repo => repo.Name == "other-repo").IsChosen = true;

        await section.SaveCommand.RunAsync();

        Assert.That(section.Error, Is.Empty);
        Assert.That(section.Branch, Is.EqualTo("sample/sample-card"), "suggested from the prefix and the card key");
        Assert.That(section.IsBranchEditable, Is.False, "the branch is fixed once a worktree exists");
        Assert.That(section.Repos.Single(repo => repo.Name == "other-repo").State, Does.StartWith("on sample/sample-card, clean"));
        Assert.That(section.Repos.Single(repo => repo.Name == "other-repo").CanToggle, Is.False);
    }

    private sealed class KeyHolder : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    private sealed class NoRefresh : Theseus.Core.Refresh.IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }

    private Workstream Card(string key, string? lastSession) =>
        new(key, "Sample " + key, "#208DD7", false, _shared, [], "Carry on.", 0, "Doing", false, false, false, lastSession,
            ["SAMPLE-1"], null, DateTimeOffset.UnixEpoch);

    private async Task<List<CardLogEntry>> ReadLogAsync(string key)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(key, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }
}
