using System.Globalization;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// A run of whole local days. Days, not instants, because each fact carries the day of its own stamped offset, so a
/// day's totals never move after the owner travels (decision 17, 2026-11-27). Weeks are ISO weeks from Monday.
/// </summary>
/// <param name="Kind">Which range it is.</param>
/// <param name="First">Its first day.</param>
/// <param name="Last">Its last day, inclusive.</param>
public sealed record TimeRange(TimeRangeKind Kind, DateOnly First, DateOnly Last)
{
    /// <summary>The range of a kind that holds <paramref name="today"/>.</summary>
    public static TimeRange For(TimeRangeKind kind, DateOnly today) => kind switch
    {
        TimeRangeKind.Yesterday => new(kind, today.AddDays(-1), today.AddDays(-1)),
        TimeRangeKind.ThisWeek => Week(kind, today),
        TimeRangeKind.LastWeek => Week(kind, today.AddDays(-7)),
        TimeRangeKind.ThisMonth => new(kind, new DateOnly(today.Year, today.Month, 1),
            new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1)),
        _ => new(kind, today, today),
    };

    /// <summary>Any two days, in either order.</summary>
    public static TimeRange Custom(DateOnly first, DateOnly last) =>
        first <= last ? new(TimeRangeKind.Custom, first, last) : new(TimeRangeKind.Custom, last, first);

    /// <summary>How many days it holds.</summary>
    public int Days => Last.DayNumber - First.DayNumber + 1;

    /// <summary>Whether a day falls inside it.</summary>
    public bool Contains(DateOnly day) => day >= First && day <= Last;

    /// <summary>The same span one step earlier: a day, a week, a month, or the custom range's own length.</summary>
    public TimeRange Previous() => Step(-1);

    /// <summary>The same span one step later.</summary>
    public TimeRange Next() => Step(1);

    /// <summary>What the filter bar shows: "This week 23-29 Nov".</summary>
    public string Label
    {
        get
        {
            var name = Kind switch
            {
                TimeRangeKind.Today => "Today",
                TimeRangeKind.Yesterday => "Yesterday",
                TimeRangeKind.ThisWeek => "This week",
                TimeRangeKind.LastWeek => "Last week",
                TimeRangeKind.ThisMonth => "This month",
                _ => "From",
            };

            return Days == 1
                ? $"{name} {First.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)}"
                : $"{name} {First.ToString("d MMM", CultureInfo.InvariantCulture)} to {Last.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
        }
    }

    // A stepped range is no longer "today" or "this week", so it reads as a plain range of dates.
    private TimeRange Step(int direction)
    {
        if (Kind == TimeRangeKind.ThisMonth || (Kind == TimeRangeKind.Custom && First.Day == 1 && Last == First.AddMonths(1).AddDays(-1)))
        {
            var first = First.AddMonths(direction);

            return new(TimeRangeKind.Custom, first, first.AddMonths(1).AddDays(-1));
        }

        return new(TimeRangeKind.Custom, First.AddDays(direction * Days), Last.AddDays(direction * Days));
    }

    private static TimeRange Week(TimeRangeKind kind, DateOnly day)
    {
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

        return new(kind, monday, monday.AddDays(6));
    }
}
