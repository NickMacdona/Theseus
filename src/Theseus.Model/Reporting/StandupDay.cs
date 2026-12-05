namespace Theseus.Model.Reporting;

/// <summary>
/// The span of time a morning standup covers (1.10, criteria 2 and 3): from 00:00 on the last working day before the day it
/// is for, so Monday's covers Friday and the weekend, until now when the day is today, or until midnight after it
/// otherwise, so a night's work is in the next morning's report. Working days are Monday to Friday; times are local.
/// </summary>
/// <param name="Day">The day the standup is for.</param>
/// <param name="Since">The last working day before it, where the span starts.</param>
/// <param name="From">00:00 local on <paramref name="Since"/>.</param>
/// <param name="To">Now when <paramref name="IsToday"/>, else 00:00 local on the day after <paramref name="Day"/>.</param>
/// <param name="IsToday">Whether the day is today, so the span ends now.</param>
public sealed record StandupDay(DateOnly Day, DateOnly Since, DateTimeOffset From, DateTimeOffset To, bool IsToday)
{
    /// <summary>The standup for a day, as of now in a zone.</summary>
    public static StandupDay For(DateOnly day, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        DateOnly since = Previous(day);
        bool isToday = day >= today;

        return new StandupDay(day, since, Midnight(since, zone), isToday ? now : Midnight(day.AddDays(1), zone), isToday);
    }

    /// <summary>The last working day before a day.</summary>
    public static DateOnly Previous(DateOnly day)
    {
        DateOnly previous = day.AddDays(-1);

        while (previous.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            previous = previous.AddDays(-1);
        }

        return previous;
    }

    /// <summary>The next working day after a day, but never after today; null when the day is today already.</summary>
    public static DateOnly? Next(DateOnly day, DateOnly today)
    {
        if (day >= today)
        {
            return null;
        }

        DateOnly next = day.AddDays(1);

        while (next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday && next < today)
        {
            next = next.AddDays(1);
        }

        return next < today ? next : today;
    }

    private static DateTimeOffset Midnight(DateOnly day, TimeZoneInfo zone)
    {
        DateTime local = day.ToDateTime(TimeOnly.MinValue);

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
