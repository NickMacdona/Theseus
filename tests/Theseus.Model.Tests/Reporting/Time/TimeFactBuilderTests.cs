using Theseus.Model.Attention;
using Theseus.Model.Reporting.Time;
using static Theseus.Tests.Reporting.Time.TimeFixtures;

namespace Theseus.Tests.Reporting.Time;

[TestFixture]
public class TimeFactBuilderTests
{
    [Test]
    public void ALineOverMidnight_IsSplitAtTheMidnightOfItsOwnStampedOffset()
    {
        // 21:00 to 23:00 UTC at +02:00 runs 23:00 to 01:00 local, so its first hour is the 28th and its second the 29th.
        AttentionInterval line = Machine("cache", At(21), At(23)) with { Offset = "+02:00" };

        IReadOnlyList<TimeFact> facts = Facts([line]);

        Assert.That(facts.Select(fact => (fact.Day, fact.Hours)), Is.EqualTo(new[] { (Day, 1.0), (Day.AddDays(1), 1.0) }));
    }

    [Test]
    public void AnUnstampedLine_TakesItsDayFromTheZoneItIsReadIn()
    {
        AttentionInterval line = new AttentionInterval(AttentionKind.Machine, "cache", At(23), At(23, 30));
        TimeZoneInfo plusTwo = TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus-two", "plus-two");

        IReadOnlyList<TimeFact> facts = TimeFactBuilder.Build([line], [], [], BoardCards(), _ => null, plusTwo, At(23));

        Assert.That(facts.Single().Day, Is.EqualTo(Day.AddDays(1)));
    }

    [Test]
    public void ALine_IsSplitWhereItsCardMovedFromOneIssueToAnother()
    {
        IReadOnlyList<TimeFact> facts = Facts(
            [Machine("cache", At(9), At(12))],
            [Start("cache", "KITE-1", At(10)), Start("cache", "KITE-2", At(11))]);

        Assert.That(facts.Select(fact => (fact.Issue, fact.Hours)), Is.EqualTo(new (string?, double)[] { (null, 1), ("KITE-1", 1), ("KITE-2", 1) }));
    }

    [Test]
    public void TimeAfterAStop_IsUnderNoIssue()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(11))], [Start("cache", "KITE-1", At(9)), Stop("cache", At(10))]);

        Assert.That(facts.Select(fact => fact.Issue), Is.EqualTo(new string?[] { "KITE-1", null }));
    }

    [Test]
    public void TimeQueuedForALock_IsTakenOutOfMachineTime_AsTimeForDoes()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(12))], waits: [new LockWait("cache", "s1", "tests", At(10), At(11))]);

        Assert.That(facts.Sum(fact => fact.Hours), Is.EqualTo(2).Within(1e-9));
    }

    [Test]
    public void AStampedLine_KeepsTheProjectItWasWrittenWith_AndIsRecorded()
    {
        AttentionInterval line = Machine("cache", At(9), At(10), project: "old-project") with { PieceId = "p-7" };

        TimeFact fact = TimeFactBuilder.Build([line], [], [], BoardCards(), Members("cache", "atlas", "cache-spike", "p-1"), TimeZoneInfo.Utc, At(23)).Single();

        Assert.That((fact.Project, fact.PieceId, fact.Attribution), Is.EqualTo(("old-project", "p-7", TimeAttribution.Recorded)));
    }

    [Test]
    public void AnUnstampedLine_IsFiledByTodaysMembership_AndMarkedInferred()
    {
        AttentionInterval line = new AttentionInterval(AttentionKind.Machine, "tidy", At(9), At(10));

        TimeFact fact = TimeFactBuilder.Build([line], [], [], BoardCards(), Members("tidy", "atlas", "tidy-up", "p-3"), TimeZoneInfo.Utc, At(23)).Single();

        Assert.That((fact.Project, fact.WorkItem, fact.Attribution), Is.EqualTo(("atlas", "tidy-up", TimeAttribution.Inferred)));
    }

    [Test]
    public void TimeAtAProjectsView_IsFiledToThatProject_UnderAPlainTitle()
    {
        AttentionInterval line = Attended("project: atlas", At(9), At(10), project: null);

        TimeFact fact = Facts([line]).Single();

        Assert.That((fact.Project, fact.CardTitle), Is.EqualTo(("atlas", "Project view (atlas)")));
    }

    [Test]
    public void AnUnmatchedTab_KeepsItsTime_UnderAnUnmatchedTitle()
    {
        TimeFact fact = Facts([Attended("unmatched: Theseus", At(9), At(10), project: null)]).Single();

        Assert.That(fact.CardTitle, Is.EqualTo("unmatched (Theseus)"));
    }
}
