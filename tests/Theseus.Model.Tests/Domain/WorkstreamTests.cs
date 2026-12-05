using Theseus.Model.Domain;

namespace Theseus.Tests.Domain;

/// <summary>What a card decides about itself: its pause, its breaker, its place and its archiving.</summary>
public sealed class WorkstreamTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void APauseByTheOwner_HasNoPauserAndNoReason()
    {
        Workstream paused = Card().Pause();

        Assert.Multiple(() =>
        {
            Assert.That(paused.IsPaused, Is.True);
            Assert.That(paused.PausedBy, Is.Null);
            Assert.That(paused.PauseReason, Is.Null);
        });
    }

    [Test]
    public void APauseByTheOwner_KeepsTheSessionsPauseAlreadyThere()
    {
        Workstream bySession = Card().Pause("lead", "Waiting on review.");

        Assert.That(bySession.Pause(), Is.SameAs(bySession));
    }

    [Test]
    public void APauseByASession_NamesItAndItsReason_AndKeepsWhenThePauseBegan()
    {
        Workstream paused = Card().Pause().PausedSince(Nine).Pause("lead", "Waiting on review.");

        Assert.Multiple(() =>
        {
            Assert.That(paused.PausedBy, Is.EqualTo("lead"));
            Assert.That(paused.PauseReason, Is.EqualTo("Waiting on review."));
            Assert.That(paused.PausedUtc, Is.EqualTo(Nine));
        });
    }

    [Test]
    public void AResume_ClearsThePauserTheReasonAndTheTime_Together()
    {
        Workstream resumed = Card().Pause("lead", "Waiting on review.").PausedSince(Nine).Resume();

        Assert.Multiple(() =>
        {
            Assert.That(resumed.IsPaused, Is.False);
            Assert.That(resumed.Hold, Is.Null);
            Assert.That(resumed.PausedBy, Is.Null);
            Assert.That(resumed.PauseReason, Is.Null);
            Assert.That(resumed.PausedUtc, Is.Null);
        });
    }

    [Test]
    public void NoSequenceOfChanges_LeavesAPauseReasonWithoutAPause()
    {
        Workstream card = Card().Pause("lead", "Waiting on review.").Resume().MoveTo("Review", "Dev").Archive().Unarchive();

        Assert.That(card.PauseReason, Is.Null);
    }

    [Test]
    public void ThePauseTime_IsStampedOnce_AndOnlyOnAPausedCard()
    {
        Workstream stamped = Card().Pause().PausedSince(Nine);

        Assert.Multiple(() =>
        {
            Assert.That(stamped.PausedSince(Nine.AddHours(1)).PausedUtc, Is.EqualTo(Nine));
            Assert.That(Card().PausedSince(Nine).PausedUtc, Is.Null);
        });
    }

    [Test]
    public void AHeldPause_PutBack_IsThePauseThatWasThere()
    {
        Workstream before = Card().Pause("lead", "Waiting on review.").PausedSince(Nine);

        Assert.That(before.Resume().WithHold(before.Hold), Is.EqualTo(before));
    }

    [Test]
    public void ABreakerTrip_IsKeptOnTheCard_AndPausesItByTheBreaker()
    {
        BreakerTrip trip = new(BreakerKind.NoProgress, "Three runs without progress.", Nine);
        Workstream tripped = Card().TripBreaker(trip, "breaker");

        Assert.Multiple(() =>
        {
            Assert.That(tripped.Breaker, Is.EqualTo(trip));
            Assert.That(tripped.PausedBy, Is.EqualTo("breaker"));
            Assert.That(tripped.PauseReason, Is.EqualTo(trip.Detail));
        });
    }

    [Test]
    public void ResettingABreaker_EndsThePauseItMade_AndStartsTheCountAgain()
    {
        BreakerTrip trip = new(BreakerKind.NoProgress, "Three runs without progress.", Nine);
        Workstream reset = Card().TripBreaker(trip, "breaker").ResetBreaker("breaker", Nine.AddHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(reset.Breaker, Is.Null);
            Assert.That(reset.IsPaused, Is.False);
            Assert.That(reset.BreakerResetUtc, Is.EqualTo(Nine.AddHours(1)));
        });
    }

    [Test]
    public void ResettingABreaker_LeavesAPauseSomeoneElseMade()
    {
        BreakerTrip trip = new(BreakerKind.NoProgress, "Three runs without progress.", Nine);
        Workstream reset = Card().TripBreaker(trip, "breaker").Pause("lead", "Hold on.").ResetBreaker("breaker", Nine);

        Assert.That(reset.PausedBy, Is.EqualTo("lead"));
    }

    [Test]
    public void AMove_SetsTheStageAndTheArea()
    {
        Workstream moved = Card().MoveTo("Review", "Dev");

        Assert.Multiple(() =>
        {
            Assert.That(moved.Column, Is.EqualTo("Review"));
            Assert.That(moved.Area, Is.EqualTo("Dev"));
        });
    }

    [Test]
    public void ArchivingAndBringingBack_ChangesOnlyWhetherItIsArchived()
    {
        Workstream card = Card().Pause();

        Assert.Multiple(() =>
        {
            Assert.That(card.Archive().IsArchived, Is.True);
            Assert.That(card.Archive().Unarchive(), Is.EqualTo(card));
        });
    }

    private static Workstream Card() =>
        new("card", "A card", "#123456", ColorIsManual: false, @"C:\work", [], "Go.", BoardOrder: 0, Column: "In progress",
            IsBlocked: false, ReopenTomorrow: true, IsArchived: false, LastSessionId: null, JiraKeys: [], StatusDocumentPath: null,
            PlanWrittenUtc: Nine);
}
