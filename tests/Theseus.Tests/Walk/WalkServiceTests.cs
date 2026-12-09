using Theseus.Core.Cards;
using Theseus.Core.Locks;
using Theseus.Core.Walk;

namespace Theseus.Tests.Walk;

[TestFixture]
public class WalkServiceTests
{
    private WalkBed _bed = null!;

    private static LockCard A => WalkBed.CardA;

    private static LockCard B => WalkBed.CardB;

    [SetUp]
    public void SetUp() => _bed = new WalkBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Enter_ClaimsEachLockOfTheStageAndTellsTheSessionOnce()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.State(WalkBed.Stack).IsHeldBy(A.Key), Is.True);
            Assert.That(_bed.Locks.State(WalkBed.Browser).IsHeldBy(A.Key), Is.True);
            Assert.That(_bed.Told(A), Is.EqualTo(new[]
            {
                "Stage Walk holds locks: sample-stack is now held by this card; sample-browser is now held by this card.",
            }));
            Assert.That(views.Single().LocksNotHeld, Is.False);
            Assert.That(views.Single().Entry!.ClaimedLocks, Is.EqualTo(new[] { WalkBed.Stack, WalkBed.Browser }));
        });
    }

    [Test]
    public async Task Enter_WithALockHeldByAnotherCardPutsThisCardInItsWaitingList()
    {
        await _bed.Locks.ClaimAsync(WalkBed.Browser, B, null, CancellationToken.None);
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.State(WalkBed.Browser).PositionOf(A.Key), Is.EqualTo(1));
            Assert.That(_bed.Told(A).Single(), Is.EqualTo(
                "Stage Walk holds locks: sample-stack is now held by this card; "
                + "sample-browser is held by card \"Card B\" (card-b), this card is number 1 in its waiting list."));
            Assert.That(views.Single().Locks.Select(stageLock => stageLock.Hold),
                Is.EqualTo(new[] { StageLockHold.Held, StageLockHold.Waiting }));
            Assert.That(views.Single().LocksNotHeld, Is.False, "a waiting lock is shown by the locks feature");
        });
    }

    [Test]
    public async Task Leave_ReleasesWhatTheEntryClaimedAndTellsTheSession()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.State(WalkBed.Stack).Holder, Is.Null);
            Assert.That(_bed.Locks.State(WalkBed.Browser).Holder, Is.Null);
            Assert.That(_bed.Told(A)[^1], Is.EqualTo("Left stage Walk: lock sample-stack released; lock sample-browser released."));
        });
    }

    [Test]
    public async Task Leave_KeepsALockTheCardHeldBeforeEntering()
    {
        await _bed.Locks.ClaimAsync(WalkBed.Stack, A, null, CancellationToken.None);
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.State(WalkBed.Stack).IsHeldBy(A.Key), Is.True);
            Assert.That(_bed.Locks.Calls, Has.None.EqualTo($"release {WalkBed.Stack} {A.Key}"));
            Assert.That(_bed.Told(A), Is.EqualTo(new[]
            {
                "Stage Walk holds locks: sample-stack was already held by this card; sample-browser is now held by this card.",
                "Left stage Walk: lock sample-browser released; lock sample-stack kept, as this stage did not claim it.",
            }));
        });
    }

    [Test]
    public async Task Leave_TakesTheCardOffAWaitingListTheEntryJoinedAndTheNextCardKeepsItsPlace()
    {
        await _bed.Locks.ClaimAsync(WalkBed.Browser, B, null, CancellationToken.None);
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.State(WalkBed.Browser).Waiting, Is.Empty);
            Assert.That(_bed.Locks.State(WalkBed.Browser).IsHeldBy(B.Key), Is.True);
            Assert.That(_bed.Told(A)[^1], Is.EqualTo("Left stage Walk: lock sample-stack released; left the waiting list of lock sample-browser."));
        });
    }

    [Test]
    public async Task Leave_GivesTheLockToTheCardWaitingForIt()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"), WalkBed.Card(B, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"), WalkBed.Card(B, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"), WalkBed.Card(B, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"), WalkBed.Card(B, "Walk"));

        Assert.That(_bed.Locks.State(WalkBed.Stack).IsHeldBy(B.Key), Is.True);
    }

    [Test]
    public async Task Move_BetweenStagesSharingALockKeepsItHeldWithoutAGap()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        _bed.Locks.Calls.Clear();

        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Review"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.Calls, Is.EqualTo(new[] { $"release {WalkBed.Browser} {A.Key}" }), "the shared lock is neither released nor claimed");
            Assert.That(_bed.Locks.State(WalkBed.Stack).IsHeldBy(A.Key), Is.True);
            Assert.That(_bed.Told(A)[^1], Is.EqualTo(
                "Left stage Walk: lock sample-stack kept for stage Review; lock sample-browser released. "
                + "Stage Review holds locks: sample-stack stays held by this card from stage Walk."));
            Assert.That(views.Single().Entry!.ClaimedLocks, Is.EqualTo(new[] { WalkBed.Stack }), "the next stage gives it back when the card leaves");
        });

        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.That(_bed.Locks.State(WalkBed.Stack).Holder, Is.Null);
    }

    [Test]
    public async Task FirstSight_InAStageClaimsNothingAndShowsTheLocksAsNotHeld()
    {
        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.Calls, Is.Empty);
            Assert.That(_bed.Told(A), Is.Empty);
            Assert.That(views.Single().LocksNotHeld, Is.True);
            Assert.That(views.Single().Entry!.FirstSight, Is.True);
            Assert.That(views.Single().Current, Is.Not.Null, "a pass starts at first sight");
        });
    }

    [Test]
    public async Task ClaimStageLocks_ClaimsWhatTheCardLacksAndLeavingGivesThemBack()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));

        string text = await _bed.Service.ClaimStageLocksAsync(A, CancellationToken.None);
        WalkView view = await _bed.Service.ViewAsync(A.Key, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(text, Is.EqualTo("Claimed the locks of stage Walk: sample-stack is now held by this card; sample-browser is now held by this card."));
            Assert.That(_bed.Told(A), Is.EqualTo(new[] { text }));
            Assert.That(view.LocksNotHeld, Is.False);
        });

        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.That(_bed.Locks.State(WalkBed.Stack).Holder, Is.Null);
    }

    [Test]
    public async Task Leave_AfterAFirstSightWithNothingClaimedReleasesNothing()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.Calls, Is.Empty);
            Assert.That(_bed.Told(A), Is.EqualTo(new[] { "Left stage Walk: no locks were claimed for this stage, so none were released." }));
        });
    }

    [Test]
    public async Task Archive_ReleasesTheStagesLocks()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Walk", archived: true));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.State(WalkBed.Stack).Holder, Is.Null);
            Assert.That(_bed.Locks.State(WalkBed.Browser).Holder, Is.Null);
            Assert.That(_bed.Told(A)[^1], Is.EqualTo("Left stage Walk: lock sample-stack released; lock sample-browser released."));
            Assert.That(views, Is.Empty);
        });
    }

    [Test]
    public async Task NewInstance_OverTheSameDataNeitherClaimsNorTellsAgain()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        int calls = _bed.Locks.Calls.Count;

        _bed.NewService();
        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.Calls, Has.Count.EqualTo(calls));
            Assert.That(_bed.Told(A), Has.Count.EqualTo(1));
            Assert.That(views.Single().Entry!.ClaimedLocks, Is.EqualTo(new[] { WalkBed.Stack, WalkBed.Browser }));
        });
    }

    [Test]
    public async Task Enter_AStageWithoutLocksStartsAPassAndTellsNothing()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        IReadOnlyList<WalkView> views = await _bed.ObserveAsync(WalkBed.Card(A, "Plain"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Locks.Calls, Is.Empty);
            Assert.That(_bed.Told(A), Is.Empty);
            Assert.That(views.Single().Current!.Stage, Is.EqualTo("Plain"));
        });
    }

    [Test]
    public async Task Observe_WithNoStagesDoesNothing()
    {
        WalkService service = new(new FakeStages(), _bed.Locks, _bed.Store, _bed.Log, _bed.Mailbox, _bed.Kinds, _bed.Clock);

        await service.ObserveAsync([WalkBed.Card(A, "Doing")], WalkBed.Lanes, CancellationToken.None);
        IReadOnlyList<WalkView> views = await service.ObserveAsync([WalkBed.Card(A, "Walk")], WalkBed.Lanes, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(views, Is.Empty);
            Assert.That(_bed.Locks.Calls, Is.Empty);
            Assert.That(_bed.Told(A), Is.Empty);
        });
    }

    [Test]
    public async Task CardLog_RecordsTheLocksAStageClaimedAndReleased()
    {
        await _bed.Locks.ClaimAsync(WalkBed.Browser, B, null, CancellationToken.None);
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Walk"));
        await _bed.ObserveAsync(WalkBed.Card(A, "Done"));

        IReadOnlyList<CardLogEntry> log = await _bed.LogAsync(A);

        Assert.That(log.Select(entry => (entry.Kind, entry.Text)), Is.EqualTo(new[]
        {
            ("stage.lock-claimed", "Stage Walk claimed lock sample-stack"),
            ("stage.lock-waiting", "Stage Walk put this card in the waiting list of lock sample-browser as number 1"),
            ("stage.lock-released", "Leaving stage Walk released lock sample-stack"),
            ("stage.lock-left-waiting-list", "Leaving stage Walk took this card off the waiting list of lock sample-browser"),
        }));
    }

    [Test]
    public async Task Passes_KeepTheLastFew()
    {
        await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));

        for (int index = 0; index < WalkService.MaxPasses + 2; index++)
        {
            await _bed.ObserveAsync(WalkBed.Card(A, "Plain"));
            await _bed.ObserveAsync(WalkBed.Card(A, "Doing"));
        }

        WalkView view = await _bed.Service.ViewAsync(A.Key, CancellationToken.None);

        Assert.That((view.Current, view.Past.Count), Is.EqualTo(((WalkPass?)null, WalkService.MaxPasses)));
    }
}
