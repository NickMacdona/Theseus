namespace Theseus.Model.Reporting.Time;

/// <summary>The ranges the Time window's filter bar offers (SUGGESTIONS.md section 2).</summary>
public enum TimeRangeKind
{
    /// <summary>Today.</summary>
    Today,

    /// <summary>Yesterday.</summary>
    Yesterday,

    /// <summary>This ISO week, Monday to Sunday.</summary>
    ThisWeek,

    /// <summary>Last ISO week.</summary>
    LastWeek,

    /// <summary>This calendar month.</summary>
    ThisMonth,

    /// <summary>Any first and last day.</summary>
    Custom,
}
