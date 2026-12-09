using Theseus.Core.Cards;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Locks;

[TestFixture]
public class LockServiceTests
{
    private LockBed _bed = null!;

    private LockService Service => _bed.Service;

    [SetUp]
    public void SetUp() => _bed = new LockBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Prepare_WritesEveryDefinedLockFree()
    {
        IReadOnlyList<LockState> states = await Service.ListAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(states.Select(state => state.Name), Is.EqualTo(new[] { LockBed.Stack, LockBed.Printer }));
            Assert.That(states.Select(state => (state.Holder, state.Waiting.Count)), Is.All.EqualTo(((LockHolder?)null, 0)));
            Assert.That(LockFiles.ReadDefinitions(_bed.Paths.DefinitionsFile).Select(definition => definition.Name),
                Is.EqualTo(new[] { LockBed.Stack, LockBed.Printer }));
        });
    }

    [Test]
    public async Task CardRemoved_ReleasesWhatTheCardHeldToTheFirstWaiterAndTakesItOffEveryWaitingList()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardC, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Printer, LockBed.CardC, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Printer, LockBed.CardA, null, CancellationToken.None);
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        IReadOnlyList<string> changes = await Service.CardRemovedAsync("CARD-A", CancellationToken.None);
        IReadOnlyList<LockState> states = await Service.ListAsync(CancellationToken.None);
        SessionMessage told = _bed.Mailbox.Pending(LockBed.CardB.Key).Single();

        Assert.Multiple(() =>
        {
            Assert.That(changes, Is.EqualTo(new[]
            {
                "released lock sample-stack, now held by card \"Card B\" (card-b)",
                "left the waiting list of lock sample-printer",
            }));
            Assert.That(states[0].Holder, Is.EqualTo(new LockHolder("card-b", "Card B", null, _bed.Clock.UtcNow)));
            Assert.That(states[0].Waiting.Select(waiter => waiter.CardKey), Is.EqualTo(new[] { "card-c" }));
            Assert.That((states[1].Holder!.CardKey, states[1].Waiting), Is.EqualTo(("card-c", Array.Empty<LockWaiter>())));
            Assert.That((told.Kind, told.Text), Is.EqualTo((LockMessages.GrantedKind,
                "Lock sample-stack is now held by this card (card \"Card A\", which held it, was deleted).")));
            Assert.That(Directory.Exists(Path.Combine(_bed.CardsRoot, LockBed.CardA.Key)) && File.Exists(Path.Combine(_bed.CardsRoot, LockBed.CardA.Key, "log.jsonl"))
                    ? File.ReadAllText(Path.Combine(_bed.CardsRoot, LockBed.CardA.Key, "log.jsonl")) : string.Empty,
                Does.Not.Contain("deleted"), "nothing is written to the log of the card that is going");
        });
    }

    [Test]
    public async Task CardRemoved_OfALockNobodyWaitsForLeavesItFreeAndOfACardWithNoLocksChangesNothing()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);

        IReadOnlyList<string> nothing = await Service.CardRemovedAsync(LockBed.CardB.Key, CancellationToken.None);
        IReadOnlyList<string> changes = await Service.CardRemovedAsync(LockBed.CardA.Key, CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(nothing, Is.Empty);
            Assert.That(changes, Is.EqualTo(new[] { "released lock sample-stack, now free" }));
            Assert.That((await _bed.StateAsync()).Holder, Is.Null);
        });
    }

    [Test]
    public async Task Claim_OfAFreeLockMakesTheCardItsHolder()
    {
        LockClaim claim = await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        LockHolder? holder = (await _bed.StateAsync()).Holder;

        Assert.Multiple(() =>
        {
            Assert.That((claim.Result, claim.Text, claim.Succeeded),
                Is.EqualTo((LockClaimResult.Acquired, "Lock sample-stack is now held by this card.", true)));
            Assert.That(holder, Is.EqualTo(new LockHolder("card-a", "Card A", "session-a", _bed.Clock.UtcNow)));
        });
    }

    [Test]
    public async Task Claim_ByTheHolderAgainChangesNothing()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        LockClaim again = await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-2", CancellationToken.None);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((again.Result, again.Text),
                Is.EqualTo((LockClaimResult.AlreadyHeld, "Lock sample-stack is already held by this card (since 09:00).")));
            Assert.That((await _bed.StateAsync()).Holder!.SessionId, Is.EqualTo("session-a"));
        });
    }

    [Test]
    public async Task Claim_OfAHeldLockJoinsTheWaitingListOnceAndNamesTheHolder()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);

        LockClaim first = await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);
        LockClaim second = await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);
        LockClaim third = await Service.ClaimAsync(LockBed.Stack, LockBed.CardC, "session-c", CancellationToken.None);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((first.Result, first.Position, first.Text), Is.EqualTo((LockClaimResult.Waiting, 1,
                "Lock sample-stack is held by card \"Card A\" (card-a) since 09:00; this card is number 1 in the waiting list.")));
            Assert.That((second.Result, second.Position), Is.EqualTo((LockClaimResult.Waiting, 1)));
            Assert.That(third.Position, Is.EqualTo(2));
            Assert.That((await _bed.StateAsync()).Waiting.Select(waiter => waiter.CardKey), Is.EqualTo(new[] { "card-b", "card-c" }));
        });
    }

    [Test]
    public async Task Claim_OfAnUnknownLockIsRefusedNamingTheKnownLocks()
    {
        LockClaim claim = await Service.ClaimAsync("missing", LockBed.CardA, null, CancellationToken.None);

        Assert.That(claim.Refusal, Is.EqualTo("There is no lock named \"missing\". The locks are: sample-stack, sample-printer."));
    }

    [Test]
    public async Task Claim_MatchesTheNameIgnoringCase()
    {
        LockClaim claim = await Service.ClaimAsync("SAMPLE-STACK", LockBed.CardA, null, CancellationToken.None);

        Assert.That((claim.Result, (await _bed.StateAsync()).IsHeldBy("card-a")), Is.EqualTo((LockClaimResult.Acquired, true)));
    }

    [Test]
    public async Task Claim_FromManyThreadsAtOnceHasExactlyOneWinner()
    {
        LockCard[] cards = [.. Enumerable.Range(1, 12).Select(index => new LockCard($"card-{index}", $"Card {index}"))];
        using Barrier start = new(cards.Length);

        LockClaim[] claims = await Task.WhenAll(cards.Select(card => Task.Run(() =>
        {
            start.SignalAndWait();

            return _bed.NewService(_bed.NewStore()).ClaimAsync(LockBed.Stack, card, null, CancellationToken.None);
        })));

        LockState state = await _bed.StateAsync();

        Assert.Multiple(() =>
        {
            Assert.That(claims.Count(claim => claim.Result == LockClaimResult.Acquired), Is.EqualTo(1));
            Assert.That(claims.Count(claim => claim.Result == LockClaimResult.Waiting), Is.EqualTo(cards.Length - 1));
            Assert.That(state.Waiting.Select(waiter => waiter.CardKey).Append(state.Holder!.CardKey),
                Is.EquivalentTo(cards.Select(card => card.Key)), "every card is either the holder or waiting, once");
        });
    }

    [Test]
    public async Task State_SurvivesANewStoreInstance()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);

        LockStore reopened = _bed.NewStore();
        await reopened.PrepareAsync(CancellationToken.None);
        LockState state = (await _bed.NewService(reopened).ListAsync(CancellationToken.None)).First();

        Assert.Multiple(() =>
        {
            Assert.That(state.Holder, Is.EqualTo(new LockHolder("card-a", "Card A", "session-a", _bed.Clock.UtcNow)));
            Assert.That(state.Waiting, Is.EqualTo(new[] { new LockWaiter("card-b", "Card B", _bed.Clock.UtcNow) }));
        });
    }

    [Test]
    public async Task Prepare_LeavesAnUnreadableStateFileAsItIs()
    {
        await File.WriteAllTextAsync(_bed.Paths.StateFile, "{ not json");

        IReadOnlyList<string> notes = await _bed.NewStore().PrepareAsync(CancellationToken.None);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(notes.Single(), Does.StartWith("Left the lock state alone"));
            Assert.That(await File.ReadAllTextAsync(_bed.Paths.StateFile), Is.EqualTo("{ not json"));
        });
    }

    [Test]
    public void List_OfAnUnreadableStateFileThrowsNamingTheFile()
    {
        File.WriteAllText(_bed.Paths.StateFile, "{ not json");

        LockFileException? thrown = Assert.ThrowsAsync<LockFileException>(() => Service.ListAsync(CancellationToken.None));

        Assert.That(thrown!.Message, Does.Contain(_bed.Paths.StateFile));
    }

    [Test]
    public async Task Release_ByTheHolderGivesTheLockToTheFirstWaiterAndTellsIt()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardC, "session-c", CancellationToken.None);
        _bed.Clock.Advance(TimeSpan.FromMinutes(30));

        LockOutcome released = await Service.ReleaseAsync(LockBed.Stack, "card-a", CancellationToken.None);
        LockState state = await _bed.StateAsync();
        SessionMessage told = _bed.Pending(LockBed.CardB).Single();

        Assert.Multiple(() =>
        {
            Assert.That(released.Text, Is.EqualTo(
                "Lock sample-stack is released; it is now held by card \"Card B\" (card-b), the first in its waiting list."));
            Assert.That(state.Holder, Is.EqualTo(new LockHolder("card-b", "Card B", null, _bed.Clock.UtcNow)));
            Assert.That(state.Waiting.Select(waiter => waiter.CardKey), Is.EqualTo(new[] { "card-c" }));
            Assert.That((told.Kind, told.Urgency, told.Text), Is.EqualTo((LockMessages.GrantedKind, MessageUrgency.Interrupt,
                "Lock sample-stack is now held by this card (released by card \"Card A\").")));
            Assert.That(_bed.Pending(LockBed.CardA), Is.Empty, "the card that released it asked for this");
            Assert.That(_bed.Pending(LockBed.CardC), Is.Empty);
        });
    }

    [Test]
    public async Task Release_ByTheHolderWithNobodyWaitingFreesTheLock()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);

        LockOutcome released = await Service.ReleaseAsync(LockBed.Stack, "card-a", CancellationToken.None);

        Assert.That((released.Text, (await _bed.StateAsync()).Holder),
            Is.EqualTo(("Lock sample-stack is released and is free.", (LockHolder?)null)));
    }

    [Test]
    public async Task Release_ByAnotherCardIsRefusedAndChangesNothing()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);

        LockOutcome refused = await Service.ReleaseAsync(LockBed.Stack, "card-c", CancellationToken.None);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(refused.Refusal, Is.EqualTo(
                "Lock sample-stack is held by card \"Card A\" (card-a), not by this card; only the holding card or the owner can release it."));
            Assert.That((await _bed.StateAsync()).IsHeldBy("card-a"), Is.True);
        });
    }

    [Test]
    public async Task Release_OfAFreeLockIsRefused()
    {
        LockOutcome refused = await Service.ReleaseAsync(LockBed.Stack, "card-a", CancellationToken.None);

        Assert.That(refused.Refusal, Is.EqualTo("Lock sample-stack is free; there is nothing to release."));
    }

    [Test]
    public async Task Release_ByAWaitingCardTakesItOffTheWaitingList()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);

        LockOutcome left = await Service.ReleaseAsync(LockBed.Stack, "card-b", CancellationToken.None);
        LockState state = await _bed.StateAsync();

        Assert.Multiple(() =>
        {
            Assert.That(left.Text, Is.EqualTo("This card has left the waiting list of lock sample-stack; it did not hold the lock."));
            Assert.That((state.IsHeldBy("card-a"), state.Waiting.Count), Is.EqualTo((true, 0)));
        });
    }

    [Test]
    public async Task LeaveWaitingList_ByACardNotWaitingIsRefused()
    {
        LockOutcome refused = await Service.LeaveWaitingListAsync(LockBed.Stack, "card-b", CancellationToken.None);

        Assert.That(refused.Refusal, Is.EqualTo("This card is not in the waiting list of lock sample-stack."));
    }

    [Test]
    public async Task LeaveWaitingList_KeepsTheOthersInOrder()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardC, null, CancellationToken.None);

        await Service.LeaveWaitingListAsync(LockBed.Stack, "card-b", CancellationToken.None);

        Assert.That((await _bed.StateAsync()).Waiting.Select(waiter => waiter.CardKey), Is.EqualTo(new[] { "card-c" }));
    }

    [Test]
    public async Task ReleaseByOwner_TellsTheHolderItLostTheLockAndTheFirstWaiterItHasIt()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);

        LockOutcome released = await Service.ReleaseByOwnerAsync(LockBed.Stack, CancellationToken.None);
        SessionMessage lost = _bed.Pending(LockBed.CardA).Single();
        SessionMessage granted = _bed.Pending(LockBed.CardB).Single();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(released.Succeeded, Is.True);
            Assert.That((await _bed.StateAsync()).IsHeldBy("card-b"), Is.True);
            Assert.That((lost.Kind, lost.Urgency, lost.Text), Is.EqualTo((LockMessages.LostKind, MessageUrgency.Normal,
                "Lock sample-stack is no longer held by this card (released by the owner).")));
            Assert.That(granted.Text, Is.EqualTo("Lock sample-stack is now held by this card (released by the owner from card \"Card A\")."));
        });
    }

    [Test]
    public async Task ReleaseByOwner_OfAFreeLockIsRefused()
    {
        LockOutcome refused = await Service.ReleaseByOwnerAsync(LockBed.Stack, CancellationToken.None);

        Assert.That(refused.Refusal, Is.EqualTo("Lock sample-stack is free; there is nothing to release."));
    }

    [Test]
    public async Task HandOver_GivesTheLockToTheNamedCardWhichLeavesTheWaitingList()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardC, "session-c", CancellationToken.None);

        LockOutcome handed = await Service.HandOverAsync(LockBed.Stack, LockBed.CardC, CancellationToken.None);
        LockState state = await _bed.StateAsync();

        Assert.Multiple(() =>
        {
            Assert.That(handed.Text, Is.EqualTo("Lock sample-stack is now held by card \"Card C\" (card-c)."));
            Assert.That(state.Holder!.CardKey, Is.EqualTo("card-c"));
            Assert.That(state.Waiting.Select(waiter => waiter.CardKey), Is.EqualTo(new[] { "card-b" }));
            Assert.That(_bed.Pending(LockBed.CardA).Single().Text, Is.EqualTo(
                "Lock sample-stack is no longer held by this card (handed over by the owner to card \"Card C\")."));
            Assert.That(_bed.Pending(LockBed.CardC).Single().Text, Is.EqualTo("Lock sample-stack is now held by this card (handed over by the owner)."));
            Assert.That(_bed.Pending(LockBed.CardB), Is.Empty);
        });
    }

    [Test]
    public async Task HandOver_OfAFreeLockTellsOnlyTheNewHolder()
    {
        LockOutcome handed = await Service.HandOverAsync(LockBed.Stack, LockBed.CardB, CancellationToken.None);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(handed.Succeeded, Is.True);
            Assert.That((await _bed.StateAsync()).IsHeldBy("card-b"), Is.True);
            Assert.That(_bed.Pending(LockBed.CardB).Single().Kind, Is.EqualTo(LockMessages.GrantedKind));
        });
    }

    [Test]
    public async Task HandOver_ToTheHolderIsRefused()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);

        LockOutcome refused = await Service.HandOverAsync(LockBed.Stack, LockBed.CardA, CancellationToken.None);

        Assert.That(refused.Refusal, Is.EqualTo("Lock sample-stack is already held by card card-a."));
    }

    [Test]
    public async Task Lock_StaysHeldWhateverBecomesOfTheHoldingCard()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, "session-a", CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, "session-b", CancellationToken.None);
        Directory.Delete(Path.Combine(_bed.CardsRoot, "card-a"), recursive: true);
        _bed.Clock.Advance(TimeSpan.FromDays(3));

        LockStore reopened = _bed.NewStore();
        await reopened.PrepareAsync(CancellationToken.None);
        LockState state = (await _bed.NewService(reopened).ListAsync(CancellationToken.None)).First();

        Assert.Multiple(() =>
        {
            Assert.That(state.IsHeldBy("card-a"), Is.True, "only the holder or the owner releases a lock");
            Assert.That(state.Waiting.Single().CardKey, Is.EqualTo("card-b"));
        });
    }

    [Test]
    public async Task HeldBy_NamesTheLocksTheCardHolds()
    {
        await Service.ClaimAsync(LockBed.Printer, LockBed.CardA, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await Service.HeldByAsync("card-a", CancellationToken.None), Is.EqualTo(new[] { LockBed.Stack, LockBed.Printer }));
            Assert.That(await Service.HeldByAsync("card-b", CancellationToken.None), Is.Empty);
        });
    }

    [Test]
    public async Task CardLog_RecordsClaimedWaitingReleasedGrantedAndHandedOver()
    {
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);
        await Service.ReleaseAsync(LockBed.Stack, "card-a", CancellationToken.None);
        await Service.HandOverAsync(LockBed.Stack, LockBed.CardC, CancellationToken.None);

        IReadOnlyList<CardLogEntry> a = await _bed.LogAsync(LockBed.CardA);
        IReadOnlyList<CardLogEntry> b = await _bed.LogAsync(LockBed.CardB);
        IReadOnlyList<CardLogEntry> c = await _bed.LogAsync(LockBed.CardC);

        Assert.Multiple(() =>
        {
            Assert.That(a.Select(entry => entry.Kind), Is.EqualTo(new[] { "lock.claimed", "lock.released" }));
            Assert.That(b.Select(entry => entry.Kind), Is.EqualTo(new[] { "lock.waiting", "lock.granted", "lock.handed-over" }));
            Assert.That(c.Select(entry => (entry.Kind, entry.Text)), Is.EqualTo(new[]
            {
                ("lock.granted", "Lock sample-stack was handed over to this card by the owner"),
            }));
        });
    }

    [Test]
    public async Task Message_TextStaysWithinTheMailboxLimitForAVeryLongTitle()
    {
        LockCard verbose = new("card-v", new string('x', 5000));
        await Service.ClaimAsync(LockBed.Stack, verbose, null, CancellationToken.None);
        await Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);

        await Service.ReleaseAsync(LockBed.Stack, "card-v", CancellationToken.None);

        Assert.That(_bed.Pending(LockBed.CardB).Single().Text.Length, Is.LessThan(SessionMessage.MaxTextLength));
    }
}
