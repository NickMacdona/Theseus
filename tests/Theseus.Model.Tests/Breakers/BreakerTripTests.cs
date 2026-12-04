using Theseus.Model.Domain;

namespace Theseus.Tests.Breakers;

[TestFixture]
public class BreakerTripTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void APauseRecordedInOlderWords_IsSaidInPlainOnes()
    {
        BreakerTrip trip = new(BreakerKind.OverTime,
            "Breaker tripped: a run was still going after 45 minutes, past its time limit and its grace, and was interrupted.", Noon);

        Assert.That(trip.Said,
            Is.EqualTo("Paused: a run was still going after 45 minutes, past its time limit, so Theseus ended it."));
    }

    [Test]
    public void APauseInTodaysWords_IsSaidAsItIs()
    {
        BreakerTrip trip = new(BreakerKind.Crashes, "Paused: it crashed or failed to start 3 times in a row. Fix the cause, then resume it.", Noon);

        Assert.That(trip.Said, Is.EqualTo(trip.Detail));
    }

    [Test]
    public void Reason_LeavesOutPausedOrStopped_ForALineThatAlreadySaysIt()
    {
        BreakerTrip stopped = new(BreakerKind.OverTime, "Stopped: its last run went on too long. Look at what it was doing, then resume it.", Noon);

        Assert.That(stopped.Reason, Is.EqualTo("its last run went on too long. Look at what it was doing, then resume it."));
    }
}
