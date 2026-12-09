using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Refresh;
using Theseus.Core.Streams;

namespace Theseus.Tests.Streams;

[TestFixture]
public class StreamLaunchContributorTests
{
    private const string CardKey = "sample-card";
    private const string Branch = "sample/sample-card";

    private static readonly string Shared = Path.Combine(Path.GetTempPath(), "sample-shared");
    private static readonly string First = Path.Combine(Path.GetTempPath(), "sample-worktrees", CardKey, "sample-repo");
    private static readonly string Second = Path.Combine(Path.GetTempPath(), "sample-worktrees", CardKey, "other-repo");

    private static readonly StreamSetup Ready = new StreamSetup.Ready(
        Path.Combine(Path.GetTempPath(), "sample-worktrees"), Path.Combine(Path.GetTempPath(), "sample-clones"), string.Empty, ["main"], "git.exe");

    private StreamBook _book = null!;
    private List<string> _prepared = null!;

    [SetUp]
    public void SetUp()
    {
        _book = new StreamBook();
        _book.SetStreams(new Dictionary<string, CardStream>());
        _book.SetCards([new Workstream(CardKey, "Sample card", "#208DD7", false, Shared, [], "Carry on.", 0, "Doing", false, false, false,
            null, ["SAMPLE-7", "SAMPLE-8"], null, DateTimeOffset.UnixEpoch)]);
        _prepared = [];
    }

    [Test]
    public void Contribute_AddsTheWorktreesTheBranchTheTicketAndAFactLine()
    {
        Put(new CardStream(Branch, Repos()));
        MadeOn(Branch, First, Second);

        LaunchDraft draft = Contribute(Ready);

        Assert.Multiple(() =>
        {
            Assert.That(draft.AddDirectories, Is.EqualTo(new[] { First, Second }));
            Assert.That(draft.Environment["THESEUS_BRANCH"], Is.EqualTo(Branch));
            Assert.That(draft.Environment["THESEUS_TICKET"], Is.EqualTo("SAMPLE-7"));
            Assert.That(draft.OpeningFacts, Is.EqualTo(new[]
            {
                $"Branch: {Branch}. Worktrees: sample-repo at {First}; other-repo at {Second}.",
            }));
            Assert.That(draft.WorkingDirectory, Is.EqualTo(Shared));
        });
    }

    [Test]
    public void Contribute_StartsACardWhoseStreamRecordsAWorkingDirectoryInItsFirstWorktree()
    {
        Put(new CardStream(Branch, Repos()) { WorkingDirectory = First });
        MadeOn(Branch, First, Second);

        LaunchDraft draft = Contribute(Ready);

        Assert.That(draft.WorkingDirectory, Is.EqualTo(First));
        Assert.That(draft.AddDirectories, Is.EqualTo(new[] { Second }), "the working directory is not added again");
    }

    [Test]
    public void Contribute_KeepsTheWorkingDirectoryOfACardWhoseStreamRecordsNone()
    {
        Put(new CardStream(Branch, Repos()));
        MadeOn(Branch, First, Second);

        LaunchDraft draft = Contribute(Ready, LaunchMode.Resume);

        Assert.That(draft.WorkingDirectory, Is.EqualTo(Shared), "a resume finds its transcript only from the folder it started in");
    }

    [Test]
    public void Contribute_RefusesWhenAWorktreeIsOnAnotherBranchAndNamesThePathAndBothBranches()
    {
        Put(new CardStream(Branch, Repos()));
        MadeOn(Branch, First);
        MadeOn("sample/someone-else", Second);

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Contribute(Ready))!;

        Assert.That(refused.Message, Does.Contain(Second).And.Contain("sample/someone-else").And.Contain(Branch));
        Assert.That(_prepared, Is.Empty, "a worktree on another branch is never touched");
    }

    [Test]
    public void Contribute_StartsMakingMissingWorktreesAndRefusesThisLaunch()
    {
        Put(new CardStream(Branch, Repos()));
        MadeOn(Branch, First);

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Contribute(Ready))!;

        Assert.That(refused.Message, Does.Contain("other-repo"));
        Assert.That(_prepared, Is.EqualTo(new[] { CardKey }));
    }

    [Test]
    public void Contribute_UsesTheLastKnownBranchWhenAStatusReadTimedOut()
    {
        Put(new CardStream(Branch, Repos()));
        MadeOn(Branch, First, Second);
        _book.PutState(new WorktreeState(Second, true, null, null, null, "git took longer than 15 seconds"));

        Assert.That(Contribute(Ready).AddDirectories, Has.Count.EqualTo(2));
    }

    [Test]
    public void Contribute_LeavesACardWithoutAStreamAlone()
    {
        LaunchDraft draft = Contribute(Ready);

        Assert.That(draft.AddDirectories, Is.Empty);
        Assert.That(draft.Environment.ContainsKey("THESEUS_BRANCH"), Is.False);
    }

    [Test]
    public void Contribute_DoesNothingWhenTheFeatureIsInert()
    {
        StreamBook unread = new();

        LaunchDraft draft = Draft(LaunchMode.FirstRun);
        new StreamLaunchContributor(new StreamSetup.Inert("not set", false), unread, _prepared.Add).Contribute(draft);

        Assert.That(draft.Environment, Is.Empty);
    }

    [Test]
    public void Contribute_RefusesACardWithAStreamWhenTheSettingsAreWrong()
    {
        Put(new CardStream(Branch, Repos()));

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
            Contribute(new StreamSetup.Invalid("The stream settings are wrong.")))!;

        Assert.That(refused.Message, Does.Contain("The stream settings are wrong."));
    }

    [Test]
    public void Contribute_RefusesUntilTheStreamsHaveBeenRead()
    {
        LaunchDraft draft = Draft(LaunchMode.FirstRun);

        Assert.Throws<InvalidOperationException>(() =>
            new StreamLaunchContributor(Ready, new StreamBook(), _prepared.Add).Contribute(draft));
    }

    [Test]
    public void BadgeFor_SaysBranchesDifferAndMarksChanges()
    {
        CardStream stream = new(Branch, Repos());
        MadeOn(Branch, First);
        _book.PutState(new WorktreeState(Second, true, "sample/someone-else", new WorktreeStatus(2, 0), null, null));

        StreamBadge badge = StreamFacets.BadgeFor(stream, _book.State, null)!;

        Assert.That(badge.BranchesDiffer, Is.True);
        Assert.That(badge.HasChanges, Is.True);
        Assert.That(badge.Text, Does.Contain("branches differ"));
        Assert.That(badge.Detail, Does.Contain("other-repo: on sample/someone-else, 2 changed, 0 untracked"));
    }

    [Test]
    public void BadgeFor_IsEqualFromOneRefreshToTheNextWhenNothingChanged()
    {
        CardStream stream = new(Branch, Repos());
        MadeOn(Branch, First, Second);

        StreamBadge? first = StreamFacets.BadgeFor(stream, _book.State, null);
        StreamBadge? second = StreamFacets.BadgeFor(stream, _book.State, null);

        Assert.That(second, Is.EqualTo(first).And.Not.SameAs(first));
        Assert.That(second!.BranchesDiffer, Is.False);
    }

    [Test]
    public void Apply_SetsTheChipAndClearsItWhenTheCardNoLongerHasAStream()
    {
        Put(new CardStream(Branch, Repos()));
        MadeOn(Branch, First, Second);
        StreamFacets facets = new(_book);
        RecordingSurface surface = new();

        facets.Apply(surface, _book.Cards);
        _book.SetStreams(new Dictionary<string, CardStream>());
        facets.Apply(surface, _book.Cards);

        Assert.That(surface.Set.Single().Facet.ViewModel, Is.InstanceOf<StreamBadge>());
        Assert.That(surface.Cleared, Is.EqualTo(new[] { (CardKey, StreamFacets.Slot) }));
    }

    private static IReadOnlyList<StreamRepo> Repos() =>
    [
        new StreamRepo("sample-repo", "https://example.invalid/sample-repo.git", First),
        new StreamRepo("other-repo", null, Second),
    ];

    private void Put(CardStream stream) => _book.PutStream(CardKey, stream);

    private void MadeOn(string branch, params string[] worktrees)
    {
        foreach (string worktree in worktrees)
        {
            _book.PutState(new WorktreeState(worktree, true, branch, new WorktreeStatus(0, 0), null, null));
        }
    }

    private LaunchDraft Contribute(StreamSetup setup, LaunchMode mode = LaunchMode.FirstRun)
    {
        LaunchDraft draft = Draft(mode);
        new StreamLaunchContributor(setup, _book, _prepared.Add).Contribute(draft);

        return draft;
    }

    private static LaunchDraft Draft(LaunchMode mode) =>
        new(new LaunchSpec("11111111-2222-4333-8444-555566667777", mode, "claude.exe", Shared, "sample", "Begin.", []), CardKey, "launch-1");

    private sealed class RecordingSurface : IBoardSurface
    {
        public List<(string Card, CardFacet Facet)> Set { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Set.Add((cardKey, facet));

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text)
        {
        }
    }
}
