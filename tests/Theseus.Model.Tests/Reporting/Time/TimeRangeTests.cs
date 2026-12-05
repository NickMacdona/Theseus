using Theseus.Model.Reporting.Time;

namespace Theseus.Tests.Reporting.Time;

[TestFixture]
public class TimeRangeTests
{
    private static readonly DateOnly Saturday = new(2026, 11, 28);

    [Test]
    public void ThisWeek_RunsFromMondayToSunday_AsAnIsoWeek()
    {
        TimeRange week = TimeRange.For(TimeRangeKind.ThisWeek, Saturday);

        Assert.That((week.First, week.Last), Is.EqualTo((new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29))));
    }

    [Test]
    public void ThisWeek_OnASunday_StillStartsTheMondayBefore()
    {
        Assert.That(TimeRange.For(TimeRangeKind.ThisWeek, new DateOnly(2026, 11, 29)).First, Is.EqualTo(new DateOnly(2026, 11, 23)));
    }

    [Test]
    public void LastWeek_IsTheWeekBefore()
    {
        Assert.That(TimeRange.For(TimeRangeKind.LastWeek, Saturday).First, Is.EqualTo(new DateOnly(2026, 11, 16)));
    }

    [Test]
    public void ThisMonth_RunsToTheMonthsLastDay()
    {
        TimeRange month = TimeRange.For(TimeRangeKind.ThisMonth, Saturday);

        Assert.That((month.First, month.Last), Is.EqualTo((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30))));
    }

    [Test]
    public void Previous_OfAMonth_IsTheWholeMonthBefore()
    {
        TimeRange previous = TimeRange.For(TimeRangeKind.ThisMonth, Saturday).Previous();

        Assert.That((previous.First, previous.Last), Is.EqualTo((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31))));
    }

    [Test]
    public void Next_OfAWeek_StepsSevenDays()
    {
        Assert.That(TimeRange.For(TimeRangeKind.ThisWeek, Saturday).Next().First, Is.EqualTo(new DateOnly(2026, 11, 30)));
    }

    [Test]
    public void Custom_TakesItsDaysInEitherOrder()
    {
        Assert.That(TimeRange.Custom(Saturday, Saturday.AddDays(-2)).First, Is.EqualTo(Saturday.AddDays(-2)));
    }

    [Test]
    public void TheIsoWeekOfADay_IsWrittenYearThenWeek()
    {
        Assert.That(TimeFact.IsoWeekOf(Saturday), Is.EqualTo("2026-W48"));
    }
}
