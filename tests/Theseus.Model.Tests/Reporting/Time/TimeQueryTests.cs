using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Reporting.Time;
using static Theseus.Tests.Reporting.Time.TimeFixtures;

namespace Theseus.Tests.Reporting.Time;

[TestFixture]
public class TimeQueryTests
{
    [Test]
    public void WallTotals_AreUnions_NotSums()
    {
        // Two cards busy 9 to 12 and 10 to 13: 6 machine hours, but the wall clock ran 4. Each card alone ran 3.
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(12)), Machine("auth", At(10), At(13), session: "s2")]);

        TimeTable table = Today([TimeDimension.Card]).Run(Data(facts));

        Assert.That(table.Rows.Select(row => row[TimeMeasure.Wall].Value), Is.EqualTo(new double?[] { 3, 3 }));
        Assert.That(table.Total[TimeMeasure.Machine].Value, Is.EqualTo(6).Within(1e-9));
        Assert.That(table.Total[TimeMeasure.Wall].Value, Is.EqualTo(4).Within(1e-9), "the total works out its own union");
    }

    [Test]
    public void TwoLevels_GiveAGroupRowThenItsChildren_AndSubtotals()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(12)), Machine("auth", At(9), At(10), session: "s2"), Machine("tidy", At(9), At(11), project: null)]);

        TimeTable table = Today([TimeDimension.Project, TimeDimension.Card]).Run(Data(facts));

        Assert.That(table.Rows.Select(row => (row.Level, row.Label, row[TimeMeasure.Machine].Text)), Is.EqualTo(new[]
        {
            (0, "atlas", "4.00"), (1, "Cache spike", "3.00"), (1, "Auth research", "1.00"),
            (0, TimeLabels.NoProject, "2.00"), (1, "Tidy up", "2.00"),
        }));
    }

    [Test]
    public void AttendedTime_ReadsNotMeasured_NeverZero_WhileTheSamplerCouldNotSeeIt()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(10))]);

        TimeTable table = Today([TimeDimension.Card]).Run(new TimeData(facts, [], [], [], []));

        Assert.That(table.Total[TimeMeasure.Attended], Is.EqualTo(new TimeCell(null, TimeLabels.NotMeasured)));
    }

    [Test]
    public void AttendedTime_OnceTrusted_IsShownAsMeasured()
    {
        IReadOnlyList<TimeFact> facts = Facts([Attended("cache", At(9), At(9, 30))]);

        Assert.That(Today([TimeDimension.Card]).Run(Data(facts)).Total[TimeMeasure.Attended].Text, Is.EqualTo("0.50"));
    }

    [Test]
    public void AttendedAndMachine_AreNeverAddedTogether()
    {
        IReadOnlyList<TimeFact> facts = Facts([Attended("cache", At(9), At(10)), Machine("cache", At(9), At(11))]);

        TimeRow total = Today([TimeDimension.Card]).Run(Data(facts)).Total;

        Assert.That((total[TimeMeasure.Attended].Value, total[TimeMeasure.Machine].Value), Is.EqualTo(((double?)1, (double?)2)));
    }

    [Test]
    public void UntrackedAndCoverage_AreWorkedOutOverMachineTime()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(13)), Attended("cache", At(9), At(13))], [Start("cache", "KITE-1", At(9)), Stop("cache", At(12))]);

        TimeRow total = Today([TimeDimension.Card]).Run(Data(facts)).Total;

        Assert.That((total[TimeMeasure.Untracked].Text, total[TimeMeasure.Coverage].Text), Is.EqualTo(("1.00", "75%")));
    }

    [Test]
    public void TimeUnderNoIssue_HasANamedRow_NeverHidden()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(11))], [Start("cache", "KITE-1", At(9)), Stop("cache", At(10))]);

        IEnumerable<string> labels = Today([TimeDimension.Issue]).Run(Data(facts)).Rows.Select(row => row.Label);

        Assert.That(labels, Is.EqualTo(new[] { "KITE-1", TimeLabels.NoIssue }));
    }

    [Test]
    public void Cost_IsShownPerCard_ButBlankPerIssue_BecauseARunCannotBeSplitThatWay()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(11))], [Start("cache", "KITE-1", At(9))]);
        RunFact[] runs = new[] { Run("cache", "Cache spike", At(9), At(11), 1.25m) };

        TimeTable byCard = Today([TimeDimension.Card]).Run(Data(facts, runs));
        TimeTable byIssue = Today([TimeDimension.Issue]).Run(Data(facts, runs));

        Assert.That(byCard.Rows.Single()[TimeMeasure.Cost].Text, Is.EqualTo("1.25"));
        Assert.That(byIssue.Rows.Single()[TimeMeasure.Cost], Is.EqualTo(TimeCell.Blank));
        Assert.That(byIssue.Total[TimeMeasure.Cost].Text, Is.EqualTo("1.25"), "the total is not split, so it keeps the cost");
    }

    [Test]
    public void Cost_IsBlank_NotZero_WhereNoRunRecordedOne()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(11))]);

        TimeTable table = Today([TimeDimension.Card]).Run(Data(facts, [Run("cache", "Cache spike", At(9), At(11), cost: null)]));

        Assert.That(table.Rows.Single()[TimeMeasure.Cost], Is.EqualTo(TimeCell.Blank));
    }

    [Test]
    public void TheClockFilter_LeavesTheOtherClocksColumnBlank()
    {
        IReadOnlyList<TimeFact> facts = Facts([Attended("cache", At(9), At(10)), Machine("cache", At(9), At(11))]);

        TimeRow total = Today([TimeDimension.Card], kind: AttentionKind.Attended).Run(Data(facts)).Total;

        Assert.That((total[TimeMeasure.Attended].Text, total[TimeMeasure.Machine]), Is.EqualTo(("1.00", TimeCell.Blank)));
    }

    [Test]
    public void TheProjectFilter_ForNoProject_KeepsOnlyAdHocTime()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(12)), Machine("tidy", At(9), At(11), project: null)]);
        TimeQuery query = new TimeQuery(new TimeFilter(TimeRange.For(TimeRangeKind.Today, Day), Project: TimeLabels.NoProject), [TimeDimension.Card], TimeMeasures.Default);

        Assert.That(query.Run(Data(facts)).Rows.Select(row => row.Label), Is.EqualTo(new[] { "Tidy up" }));
    }

    [Test]
    public void DaysOutsideTheRange_AreLeftOut()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9).AddDays(-1), At(10).AddDays(-1)), Machine("cache", At(9), At(10))]);

        Assert.That(Today([TimeDimension.Card]).Run(Data(facts)).Total[TimeMeasure.Machine].Value, Is.EqualTo(1).Within(1e-9));
    }

    [Test]
    public void ACardOffTheBoard_IsOneRow_UnderItsTabTitle_ThoughItsLinesKnowOnlyItsKey()
    {
        IReadOnlyList<TimeFact> facts = TimeFactBuilder.Build([Machine("gone-card", At(9), At(10))], [], [], [], _ => null, TimeZoneInfo.Utc, At(23));
        OpenTime[] open = new[] { new OpenTime("gone-card", "Gone card", null, null, Day, TimeSpan.FromHours(2)) };

        IReadOnlyList<TimeRow> rows = Today([TimeDimension.Card]).Run(Data(facts, open: open)).Rows;

        Assert.That(rows.Select(row => (row.Label, row[TimeMeasure.Machine].Text, row[TimeMeasure.Open].Text)),
            Is.EqualTo(new[] { ("Gone card", "1.00", "2.00") }));
    }

    [Test]
    public void TwoCardsWithOneTitle_StayTwoRows()
    {
        Workstream[] cards = new[] { Card("a", "Same"), Card("b", "Same") };
        IReadOnlyList<TimeFact> facts = TimeFactBuilder.Build([Machine("a", At(9), At(10)), Machine("b", At(9), At(11), session: "s2")], [], [], cards, _ => null, TimeZoneInfo.Utc, At(23));

        Assert.That(Today([TimeDimension.Card]).Run(Data(facts)).Rows, Has.Count.EqualTo(2));
    }

    [Test]
    public void DayRows_ReadInCalendarOrder()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(10)), Machine("cache", At(9).AddDays(-1), At(15).AddDays(-1))]);
        TimeQuery query = new TimeQuery(new TimeFilter(TimeRange.For(TimeRangeKind.ThisWeek, Day)), [TimeDimension.Day], TimeMeasures.Default);

        Assert.That(query.Run(Data(facts)).Rows.Select(row => row.Label), Is.EqualTo(new[] { "2026-11-27 Fri", "2026-11-28 Sat" }));
    }
}
