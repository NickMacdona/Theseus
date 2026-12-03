using Theseus.Model.Reporting;

namespace Theseus.Tests.Reporting;

/// <summary>
/// 1.10, criteria 2 and 3: the standup for a day covers from 00:00 on the last working day before it until now when it is
/// today, or until midnight after it otherwise. Previous and Next step one working day; Next stops at today.
/// </summary>
[TestFixture]
public class StandupDayTests
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");

    [Test]
    public void Monday_CoversFriday_TheWeekend_AndMondayMorning()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

        StandupDay window = StandupDay.For(new DateOnly(2026, 11, 30), now, London);

        Assert.Multiple(() =>
        {
            Assert.That(window.From, Is.EqualTo(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero)));
            Assert.That(window.To, Is.EqualTo(now));
            Assert.That(window.IsToday, Is.True);
            Assert.That(window.Since, Is.EqualTo(new DateOnly(2026, 11, 27)));
        });
    }

    [Test]
    public void Friday_CoversThursday_AndFridayMorning()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

        StandupDay window = StandupDay.For(new DateOnly(2026, 11, 27), now, London);

        Assert.That(window.From, Is.EqualTo(new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void APastDay_EndsAtMidnightAfterIt()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        StandupDay window = StandupDay.For(new DateOnly(2026, 11, 26), now, London);

        Assert.Multiple(() =>
        {
            Assert.That(window.From, Is.EqualTo(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero)));
            Assert.That(window.To, Is.EqualTo(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero)));
            Assert.That(window.IsToday, Is.False);
        });
    }

    [Test]
    public void ASaturday_CoversFriday()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        Assert.That(StandupDay.For(new DateOnly(2026, 11, 28), now, London).Since, Is.EqualTo(new DateOnly(2026, 11, 27)));
    }

    [Test]
    public void Previous_FromMonday_IsFriday() =>
        Assert.That(StandupDay.Previous(new DateOnly(2026, 11, 30)), Is.EqualTo(new DateOnly(2026, 11, 27)));

    [Test]
    public void Next_StepsOneWorkingDay()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StandupDay.Next(new DateOnly(2026, 11, 26), today: new DateOnly(2026, 12, 4)), Is.EqualTo(new DateOnly(2026, 11, 27)));
            Assert.That(StandupDay.Next(new DateOnly(2026, 11, 27), today: new DateOnly(2026, 12, 4)), Is.EqualTo(new DateOnly(2026, 11, 30)));
        });
    }

    [Test]
    public void Next_StopsAtToday()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StandupDay.Next(new DateOnly(2026, 11, 27), today: new DateOnly(2026, 11, 28)), Is.EqualTo(new DateOnly(2026, 11, 28)),
                "from Friday on a Saturday, Next is today, not Monday");
            Assert.That(StandupDay.Next(new DateOnly(2026, 11, 28), today: new DateOnly(2026, 11, 28)), Is.Null);
        });
    }

    [Test]
    public void ADayAfterTheClocksGoForward_StartsAtLocalMidnight()
    {
        DateTimeOffset now = new DateTimeOffset(2027, 3, 30, 9, 0, 0, TimeSpan.FromHours(1));

        StandupDay window = StandupDay.For(new DateOnly(2027, 3, 30), now, London);

        Assert.Multiple(() =>
        {
            Assert.That(window.From, Is.EqualTo(new DateTimeOffset(2027, 3, 29, 0, 0, 0, TimeSpan.FromHours(1))));
            Assert.That(window.From.Offset, Is.EqualTo(TimeSpan.FromHours(1)));
        });
    }
}
