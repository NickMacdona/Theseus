using Theseus.Core.Stopping;

namespace Theseus.Tests.Stopping;

[TestFixture]
public class ExitsTypedTests
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";

    private static readonly DateTimeOffset FirstStop = new(2026, 11, 18, 15, 19, 15, TimeSpan.Zero);

    [Test]
    public void AlreadyTyped_IsFalseBeforeAnythingWasTyped()
    {
        ExitsTyped exits = new();

        Assert.That(exits.AlreadyTyped(Request(FirstStop)), Is.False);
        Assert.That(exits.AlreadyTyped(null), Is.False);
    }

    [Test]
    public void AlreadyTyped_RemembersTheStopItTypedFor()
    {
        ExitsTyped exits = new();

        exits.Typed(Request(FirstStop));

        Assert.That(exits.AlreadyTyped(Request(FirstStop)), Is.True, "typing /exit twice into one stop lands in whatever came next");
    }

    [Test]
    public void AlreadyTyped_TreatsALaterStopOfTheSameSessionAsANewStop()
    {
        ExitsTyped exits = new();

        exits.Typed(Request(FirstStop));

        Assert.That(exits.AlreadyTyped(Request(FirstStop.AddMinutes(40))), Is.False,
            "a session resumed under the same identifier must be closed by a later stop");
    }

    [Test]
    public void AlreadyTyped_TreatsAStopOfAnotherSessionAtTheSameMomentAsAStopOfItsOwn()
    {
        ExitsTyped exits = new();

        exits.Typed(Request(FirstStop));

        Assert.That(exits.AlreadyTyped(Request(FirstStop) with { SessionId = "7349cf18-7efe-417e-92f5-bbc8c4d513a0" }),
            Is.False, "several sessions are routinely stopped within the same second");
    }

    [Test]
    public void AlreadyTyped_IgnoresTheCaseOfTheSessionIdAndTheOffsetOfTheTime()
    {
        ExitsTyped exits = new();

        exits.Typed(Request(FirstStop));

        Assert.That(exits.AlreadyTyped(Request(FirstStop.ToOffset(TimeSpan.FromHours(1))) with { SessionId = SessionId.ToUpperInvariant() }),
            Is.True);
    }

    private static PendingStopRequest Request(DateTimeOffset requested) =>
        new(SessionId, "stop-check-stays-idle", "Stop check: stays idle", "Write a handoff and stop.",
            requested, requested.AddHours(4));
}
