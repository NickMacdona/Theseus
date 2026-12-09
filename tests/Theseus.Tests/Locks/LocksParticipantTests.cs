using Theseus.App.Features.Locks;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Locks;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.Tests.Locks;

[TestFixture]
public class LocksParticipantTests
{
    private LockBed _bed = null!;
    private LocksPanelViewModel _panel = null!;
    private LocksParticipant _participant = null!;
    private Requests _requests = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new LockBed();
        _requests = new Requests();
        _panel = new LocksPanelViewModel(_bed.Service, _requests);
        _participant = new LocksParticipant(_bed.Service, _bed.Store, _panel, TimeZoneInfo.Utc);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Gather_BadgesTheHolderAndTheWaitingCardsAndClearsTheRest()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await _bed.Service.ClaimAsync(LockBed.Printer, LockBed.CardA, null, CancellationToken.None);
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);

        Surface surface = await GatherAsync();

        Assert.Multiple(() =>
        {
            Assert.That(surface.Facets[("card-a", LocksParticipant.HoldsSlot)], Is.EqualTo(new LockBadge("holds sample-stack, sample-printer", true)));
            Assert.That(surface.Facets[("card-b", LocksParticipant.WaitingSlot)], Is.EqualTo(new LockBadge("waiting for sample-stack", false)));
            Assert.That(surface.Cleared, Is.SupersetOf(new[] { ("card-a", LocksParticipant.WaitingSlot), ("card-b", LocksParticipant.HoldsSlot),
                ("card-c", LocksParticipant.HoldsSlot), ("card-c", LocksParticipant.WaitingSlot) }));
        });
    }

    [Test]
    public async Task Gather_ShowsAHolderWithNoLiveSessionAsNotRunning()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);

        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];

        Assert.Multiple(() =>
        {
            Assert.That(row.HolderText, Is.EqualTo("Held by card \"Card A\" (card-a) since 09:00"));
            Assert.That(row.HolderNotRunning, Is.True);
        });
    }

    [Test]
    public async Task Gather_ShowsAHolderWhoseCardHasALiveSessionAsRunning()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "an-older-session", CancellationToken.None);

        await GatherAsync(live: "session-a");

        Assert.That(_panel.Locks[0].HolderNotRunning, Is.False);
    }

    [Test]
    public async Task Gather_ListsTheWaitingCardsInOrderAndOffersThemFirstForAHandOver()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardC, null, CancellationToken.None);

        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];

        Assert.Multiple(() =>
        {
            Assert.That(row.Waiting, Is.EqualTo(new[] { "1. card \"Card C\" (card-c)" }));
            Assert.That(row.Candidates.Select(candidate => candidate.Label), Is.EqualTo(new[] { "Card C (waiting, number 1)", "Card B" }));
            Assert.That(_panel.Locks[1].HolderText, Is.EqualTo("Free"));
        });
    }

    [Test]
    public async Task Gather_KeepsTheRowAndItsChoiceAcrossRefreshes()
    {
        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];
        row.SelectedCandidate = row.Candidates.Single(candidate => candidate.Key == "card-b");

        await GatherAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_panel.Locks[0], Is.SameAs(row));
            Assert.That(row.SelectedCandidate?.Key, Is.EqualTo("card-b"));
        });
    }

    [Test]
    public async Task Gather_RaisesANoticeOnceWhenTheGuardsDefinitionsFileIsMissing()
    {
        File.Delete(_bed.Paths.DefinitionsFile);

        Surface first = await GatherAsync();
        Surface second = await GatherAsync();

        Assert.Multiple(() =>
        {
            Assert.That(first.Notices.Single(), Does.StartWith("The lock guard is not working").And.Contain(_bed.Paths.DefinitionsFile));
            Assert.That(second.Notices, Is.Empty, "the same problem is not raised again on every refresh");
            Assert.That(_panel.Problem, Is.EqualTo(first.Notices.Single()));
        });
    }

    [Test]
    public async Task Gather_RaisesANoticeWhenTheDefinitionsNoLongerMatchThePack()
    {
        File.WriteAllText(_bed.Paths.DefinitionsFile, LockFiles.DefinitionsJson([LockBed.Definitions[0]]));

        Surface surface = await GatherAsync();

        Assert.That(surface.Notices.Single(), Does.Contain("no longer holds the pack's locks"));
    }

    [Test]
    public async Task Gather_ShowsAnUnreadableStateAsAProblem()
    {
        File.WriteAllText(_bed.Paths.StateFile, "{ not json");

        Surface surface = await GatherAsync();

        Assert.Multiple(() =>
        {
            Assert.That(surface.Notices.Single(), Does.StartWith("The lock state cannot be read"));
            Assert.That(_panel.Locks, Is.Empty);
        });
    }

    [Test]
    public async Task Release_AsksForConfirmationInThePanelBeforeReleasing()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];

        await row.ReleaseCommand.ExecuteAsync(null);
        bool heldWhileAsking = (await _bed.StateAsync()).IsHeldBy("card-a");
        await row.ConfirmReleaseCommand.ExecuteAsync(null);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(heldWhileAsking, Is.True);
            Assert.That((await _bed.StateAsync()).Holder, Is.Null);
            Assert.That((row.IsConfirmingRelease, row.HasFailure, row.IsBusy), Is.EqualTo((false, false, false)));
            Assert.That(_requests.Reasons, Is.Not.Empty);
        });
    }

    [Test]
    public async Task Release_CancelledLeavesTheLockHeld()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];

        await row.ReleaseCommand.ExecuteAsync(null);
        await row.CancelReleaseCommand.ExecuteAsync(null);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(row.IsConfirmingRelease, Is.False);
            Assert.That(row.ConfirmReleaseCommand.CanExecute(null), Is.False);
            Assert.That((await _bed.StateAsync()).IsHeldBy("card-a"), Is.True);
        });
    }

    [Test]
    public async Task Release_IsNotOfferedForAFreeLock()
    {
        await GatherAsync();

        Assert.That(_panel.Locks[0].ReleaseCommand.CanExecute(null), Is.False);
    }

    [Test]
    public async Task HandOver_GivesTheLockToTheChosenCard()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];

        row.SelectedCandidate = row.Candidates.Single(candidate => candidate.Key == "card-c");
        await row.HandOverCommand.ExecuteAsync(null);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await _bed.StateAsync()).IsHeldBy("card-c"), Is.True);
            Assert.That(row.SelectedCandidate, Is.Null);
        });
    }

    [Test]
    public async Task HandOver_ThatFailsShowsWhyInTheRow()
    {
        await GatherAsync();
        LockRowViewModel row = _panel.Locks[0];
        row.SelectedCandidate = row.Candidates[0];
        File.WriteAllText(_bed.Paths.StateFile, "{ not json");

        await row.HandOverCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(row.Failure, Does.StartWith("Could not hand over lock sample-stack:"));
            Assert.That(row.IsBusy, Is.False);
        });
    }

    private async Task<Surface> GatherAsync(string? live = null)
    {
        DateTimeOffset now = _bed.Clock.UtcNow;
        BoardSnapshot snapshot = new(
            [Card(LockBed.CardA, "session-a"), Card(LockBed.CardB, null), Card(LockBed.CardC, null)],
            live is null ? [] : [new LiveSession(42, live, null, null, "busy", "cli", now)],
            now);
        Surface surface = new();

        (await _participant.GatherAsync(snapshot, CancellationToken.None))(surface);

        return surface;
    }

    private Workstream Card(LockCard card, string? lastSession) =>
        new(card.Key, card.Title, "#208DD7", false, _bed.Root, [], "Carry on.", 0, "Doing", false, false, false, lastSession, [], null,
            _bed.Clock.UtcNow);

    private sealed class Surface : IBoardSurface
    {
        public Dictionary<(string Card, string Slot), object> Facets { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public List<string> Notices { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet.ViewModel;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Notices.Add(text);
    }

    private sealed class Requests : IRefreshRequests
    {
        public List<string> Reasons { get; } = [];

        public void Request(string reason) => Reasons.Add(reason);
    }
}
