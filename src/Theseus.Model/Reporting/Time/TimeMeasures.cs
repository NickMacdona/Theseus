namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Each measure's heading and definition, shared by the screen's tooltips, the exports' headers and the About sheet, so
/// they cannot drift apart. The four default columns are the first increment's, cut down by review (2026-11-27).
/// </summary>
public static class TimeMeasures
{
    /// <summary>The columns shown before the column chooser is used.</summary>
    public static IReadOnlyList<TimeMeasure> Default { get; } =
        [TimeMeasure.Attended, TimeMeasure.Machine, TimeMeasure.Untracked, TimeMeasure.Coverage];

    /// <summary>Every column, in the order they are shown.</summary>
    public static IReadOnlyList<TimeMeasure> All { get; } = Enum.GetValues<TimeMeasure>();

    /// <summary>The grouping a measure from the ledger can be split by: a run cannot be divided by issue or clock.</summary>
    public static IReadOnlySet<TimeDimension> RunDimensions { get; } = new HashSet<TimeDimension>
    {
        TimeDimension.Project, TimeDimension.Card, TimeDimension.Area, TimeDimension.Day, TimeDimension.Week, TimeDimension.WorkItem,
    };

    /// <summary>The grouping the open time can be split by: it is known per card per day only.</summary>
    public static IReadOnlySet<TimeDimension> OpenDimensions { get; } = new HashSet<TimeDimension>
    {
        TimeDimension.Project, TimeDimension.Card, TimeDimension.Area, TimeDimension.Day, TimeDimension.Week,
    };

    /// <summary>The column heading.</summary>
    public static string Heading(TimeMeasure measure) => measure switch
    {
        TimeMeasure.Attended => "Attended h",
        TimeMeasure.Machine => "Machine h",
        TimeMeasure.Untracked => "Untracked h",
        TimeMeasure.Coverage => "Coverage %",
        TimeMeasure.Wall => "Wall h",
        TimeMeasure.Open => "Open h",
        TimeMeasure.Cost => "Cost $",
        TimeMeasure.Tokens => "Tokens",
        _ => "Runs",
    };

    /// <summary>What it means, for the tooltip and the About sheet.</summary>
    public static string Definition(TimeMeasure measure) => measure switch
    {
        TimeMeasure.Attended => "You at the card: its terminal tab or its Theseus window in front, with input in the last 5 minutes. "
                                + "Reads \"not measured\", never 0, for any stretch the sampler could not see.",
        TimeMeasure.Machine => "Time the card's sessions were working, added up across sessions, less time queued for a lock. Adds up across rows.",
        TimeMeasure.Untracked => "Time under no Jira issue: machine time, or attended time when only attended time is shown.",
        TimeMeasure.Coverage => "The share of that time a session had put under a Jira issue.",
        TimeMeasure.Wall => "Time when at least one session was working. Smaller than machine time when sessions ran at once. "
                            + "It does not add up: each total works out its own.",
        TimeMeasure.Open => "How long the card's sessions were open, the old day report's figure. Blank when grouped by anything but "
                            + "project, card, area, day or week.",
        TimeMeasure.Cost => "Cost from the run ledger: headless runs only. Blank, never 0, where no run recorded one, and when "
                            + "grouped by issue or clock, because a run cannot be split that way.",
        TimeMeasure.Tokens => "Input, output and cache-write tokens from the run ledger. Blank where there is no ledger record.",
        _ => "Headless runs in the run ledger.",
    };
}
