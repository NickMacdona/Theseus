using System.Globalization;

namespace Theseus.Core.AgentTime;

public static class TimeArithmetic
{
    /// <summary>What is left of a stretch once the sleep intervals are taken out of it.</summary>
    /// <param name="sleeps">Ordered by start.</param>
    public static IEnumerable<UtcSpan> Awake(UtcSpan span, IReadOnlyList<UtcSpan> sleeps)
    {
        DateTimeOffset cursor = span.Start;

        foreach (UtcSpan sleep in sleeps)
        {
            if (sleep.End <= cursor)
            {
                continue;
            }

            if (sleep.Start >= span.End)
            {
                break;
            }

            if (sleep.Start > cursor)
            {
                yield return new UtcSpan(cursor, sleep.Start);
            }

            cursor = sleep.End;

            if (cursor >= span.End)
            {
                yield break;
            }
        }

        if (cursor < span.End)
        {
            yield return new UtcSpan(cursor, span.End);
        }
    }

    public static IReadOnlyList<UtcSpan> Awake(IEnumerable<UtcSpan> spans, IReadOnlyList<UtcSpan> sleeps) =>
        [.. spans.SelectMany(span => Awake(span, sleeps))];

    /// <summary>A stretch cut at each local midnight, each piece with the local day it falls on.</summary>
    public static IEnumerable<(DateOnly Day, UtcSpan Span)> ByLocalDay(UtcSpan span, TimeZoneInfo zone)
    {
        DateTimeOffset cursor = span.Start;

        while (cursor < span.End)
        {
            DateOnly day = LocalDay(cursor, zone);
            DateTimeOffset midnight = StartOfDay(day.AddDays(1), zone);
            DateTimeOffset end = midnight < span.End && midnight > cursor ? midnight : span.End;

            yield return (day, new UtcSpan(cursor, end));

            cursor = end;
        }
    }

    public static DateOnly LocalDay(DateTimeOffset at, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    public static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        DateTime local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // Midnight does not exist on a day the clocks go forward at midnight; the day then starts when they land.
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(15);
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>A stretch cut at each change of ticket, each piece with the ticket it belongs to.</summary>
    public static IEnumerable<(string? Ticket, UtcSpan Span)> ByTicket(UtcSpan span, CardTimeData data)
    {
        DateTimeOffset cursor = span.Start;

        foreach (TicketChange change in data.TicketHistory.Skip(1))
        {
            if (change.AtUtc <= cursor)
            {
                continue;
            }

            if (change.AtUtc >= span.End)
            {
                break;
            }

            yield return (data.TicketAt(cursor), new UtcSpan(cursor, change.AtUtc));

            cursor = change.AtUtc;
        }

        if (cursor < span.End)
        {
            yield return (data.TicketAt(cursor), new UtcSpan(cursor, span.End));
        }
    }

    public static double Seconds(IEnumerable<UtcSpan> spans) => spans.Sum(span => span.Seconds);

    /// <summary>The seconds of these stretches that fall on one local day.</summary>
    public static double SecondsOn(IEnumerable<UtcSpan> spans, DateOnly day, TimeZoneInfo zone)
    {
        UtcSpan window = new(StartOfDay(day, zone), StartOfDay(day.AddDays(1), zone));

        return spans.Sum(span => Overlap(span, window));
    }

    public static double Overlap(UtcSpan left, UtcSpan right)
    {
        DateTimeOffset start = left.Start > right.Start ? left.Start : right.Start;
        DateTimeOffset end = left.End < right.End ? left.End : right.End;

        return end > start ? (end - start).TotalSeconds : 0;
    }

    /// <summary>A duration the way the board shows it: <c>45s</c>, <c>12m</c>, <c>3h 10m</c>.</summary>
    public static string Text(double seconds)
    {
        long whole = (long)Math.Round(Math.Abs(seconds), MidpointRounding.AwayFromZero);

        if (whole < 60)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{whole}s");
        }

        long minutes = (long)Math.Round(whole / 60.0, MidpointRounding.AwayFromZero);

        if (minutes < 60)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{minutes}m");
        }

        return minutes % 60 == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}h")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}h {minutes % 60:00}m");
    }
}
