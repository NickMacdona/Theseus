using System.Globalization;
using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// A filter, up to three levels of grouping and the measures to show: the one query the screen, the CSV, the workbook and
/// Copy all run. Attended and machine time are never added together.
/// </summary>
/// <param name="Filter">What to keep.</param>
/// <param name="GroupBy">The grouping, outermost first; at most three levels, no level twice.</param>
/// <param name="Measures">The columns, in order.</param>
public sealed record TimeQuery(TimeFilter Filter, IReadOnlyList<TimeDimension> GroupBy, IReadOnlyList<TimeMeasure> Measures)
{
    /// <summary>The most levels of grouping a query takes.</summary>
    public const int MaxLevels = 3;

    /// <summary>Runs the query over the data.</summary>
    public TimeTable Run(TimeData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        List<TimeDimension> levels = GroupBy.Distinct().Take(MaxLevels).ToList();
        List<TimeFact> facts = data.Facts.Where(Filter.Passes).OrderBy(fact => fact.Start).ToList();
        List<RunFact> runs = data.Runs.Where(Filter.Passes).ToList();
        List<OpenTime> open = data.Open.Where(Filter.Passes).ToList();
        bool notMeasured = MethodBreaks.AttendedIsUnmeasured(Start(Filter.Range.First), Start(Filter.Range.Last.AddDays(1)), data.Breaks);
        Context context = new Context(levels, notMeasured);
        List<TimeRow> rows = new List<TimeRow>();

        Group(context, facts, runs, open, 0, [], rows);

        return new TimeTable(this, rows, Row(context, -1, [], facts, runs, open, hasChildren: rows.Count > 0), facts, runs)
        {
            AttendedNotMeasured = notMeasured,
        };
    }

    /// <summary>The label a fact has at a level.</summary>
    public static string KeyOf(TimeDimension dimension, TimeFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);

        return dimension switch
        {
            TimeDimension.Project => fact.Project ?? TimeLabels.NoProject,
            TimeDimension.Card => fact.CardTitle,
            TimeDimension.Area => string.IsNullOrWhiteSpace(fact.Area) ? TimeLabels.NoArea : fact.Area,
            TimeDimension.Day => DayLabel(fact.Day),
            TimeDimension.Week => fact.Week,
            TimeDimension.Issue => fact.Issue ?? TimeLabels.NoIssue,
            TimeDimension.Kind => fact.Kind == AttentionKind.Attended ? "Attended" : "Machine",
            _ => fact.WorkItem ?? TimeLabels.NoWorkItem,
        };
    }

    /// <summary>What a grouping is called in the filter bar and an export's header.</summary>
    public static string NameOf(TimeDimension dimension) => dimension switch
    {
        TimeDimension.Issue => "Jira issue",
        TimeDimension.Kind => "Clock",
        TimeDimension.WorkItem => "Work item",
        _ => dimension.ToString(),
    };

    /// <summary>A day as rows show it, sortable as text: <c>2026-11-28 Sat</c>.</summary>
    public static string DayLabel(DateOnly day) => day.ToString("yyyy-MM-dd ddd", CultureInfo.InvariantCulture);

    private static string? RunKeyOf(TimeDimension dimension, RunFact run) => dimension switch
    {
        TimeDimension.Project => run.Project ?? TimeLabels.NoProject,
        TimeDimension.Card => run.CardTitle,
        TimeDimension.Area => string.IsNullOrWhiteSpace(run.Area) ? TimeLabels.NoArea : run.Area,
        TimeDimension.Day => DayLabel(run.Day),
        TimeDimension.Week => run.Week,
        TimeDimension.WorkItem => run.WorkItem ?? TimeLabels.NoWorkItem,
        _ => null,
    };

    private static string? OpenKeyOf(TimeDimension dimension, OpenTime open) => dimension switch
    {
        TimeDimension.Project => open.Project ?? TimeLabels.NoProject,
        TimeDimension.Card => open.CardTitle,
        TimeDimension.Area => string.IsNullOrWhiteSpace(open.Area) ? TimeLabels.NoArea : open.Area,
        TimeDimension.Day => DayLabel(open.Day),
        TimeDimension.Week => open.Week,
        _ => null,
    };

    private static DateTimeOffset Start(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private void Group(
        Context context, List<TimeFact> facts, List<RunFact> runs, List<OpenTime> open, int level, IReadOnlyList<string> path, List<TimeRow> rows)
    {
        if (level >= context.Levels.Count)
        {
            return;
        }

        // A card is grouped by its key, not its title: a card no longer on the board is titled by its key in the attention
        // lines but by its tab title in the run log, and two cards may share a title.
        TimeDimension dimension = context.Levels[level];
        bool byCard = dimension == TimeDimension.Card;
        ILookup<string, TimeFact> factsBy = facts.ToLookup(fact => byCard ? fact.Card : KeyOf(dimension, fact), StringComparer.OrdinalIgnoreCase);
        ILookup<string, RunFact> runsBy = runs.Where(run => RunKeyOf(dimension, run) is not null)
            .ToLookup(run => byCard ? run.Card : RunKeyOf(dimension, run)!, StringComparer.OrdinalIgnoreCase);
        ILookup<string, OpenTime> openBy = open.Where(each => OpenKeyOf(dimension, each) is not null)
            .ToLookup(each => byCard ? each.Card : OpenKeyOf(dimension, each)!, StringComparer.OrdinalIgnoreCase);
        List<(string Key, List<TimeFact> Facts, List<RunFact> Runs, List<OpenTime> Open)> groups = factsBy.Select(group => group.Key).Concat(runsBy.Select(group => group.Key)).Concat(openBy.Select(group => group.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(id => (Key: byCard ? CardTitle(id, factsBy[id], runsBy[id], openBy[id]) : id, Facts: factsBy[id].ToList(),
                Runs: runsBy[id].ToList(), Open: openBy[id].ToList()))
            .ToList();

        foreach ((string Key, List<TimeFact> Facts, List<RunFact> Runs, List<OpenTime> Open) group in Ordered(dimension, groups))
        {
            List<string> childPath = [.. path, group.Key];
            List<TimeRow> childRows = new List<TimeRow>();
            Group(context, group.Facts, group.Runs, group.Open, level + 1, childPath, childRows);

            rows.Add(Row(context, level, childPath, group.Facts, group.Runs, group.Open, hasChildren: childRows.Count > 0));
            rows.AddRange(childRows);
        }
    }

    // The card's own title where any record knows one; its key only when none does.
    private static string CardTitle(string key, IEnumerable<TimeFact> facts, IEnumerable<RunFact> runs, IEnumerable<OpenTime> open) =>
        facts.Select(fact => fact.CardTitle).Concat(runs.Select(run => run.CardTitle)).Concat(open.Select(each => each.CardTitle))
            .FirstOrDefault(title => !string.Equals(title, key, StringComparison.OrdinalIgnoreCase))
        ?? facts.Select(fact => fact.CardTitle).FirstOrDefault() ?? key;

    // Days and weeks read in calendar order; anything else largest first, with the named "(no ...)" rows last.
    private static IEnumerable<(string Key, List<TimeFact> Facts, List<RunFact> Runs, List<OpenTime> Open)> Ordered(
        TimeDimension dimension, List<(string Key, List<TimeFact> Facts, List<RunFact> Runs, List<OpenTime> Open)> groups) =>
        dimension is TimeDimension.Day or TimeDimension.Week
            ? groups.OrderBy(group => group.Key, StringComparer.Ordinal)
            : groups.OrderBy(group => group.Key.StartsWith('(') ? 1 : 0)
                .ThenByDescending(group => group.Facts.Sum(fact => fact.Hours) + group.Open.Sum(each => each.Worked.TotalHours))
                .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase);

    private TimeRow Row(
        Context context, int level, IReadOnlyList<string> path, List<TimeFact> facts, List<RunFact> runs, List<OpenTime> open, bool hasChildren)
    {
        Dictionary<TimeMeasure, TimeCell> cells = new Dictionary<TimeMeasure, TimeCell>();
        // A row is split by its own level and those above it only, so a project row keeps its cost under issue rows.
        List<TimeDimension> levels = context.Levels.Take(level + 1).ToList();
        bool runsSplit = levels.All(TimeMeasures.RunDimensions.Contains);
        bool openSplit = levels.All(TimeMeasures.OpenDimensions.Contains);
        List<TimeFact> attended = facts.Where(fact => fact.Kind == AttentionKind.Attended).ToList();
        List<TimeFact> machine = facts.Where(fact => fact.Kind == AttentionKind.Machine).ToList();
        List<TimeFact> basis = Filter.Kind == AttentionKind.Attended ? attended : machine;
        double basisHours = basis.Sum(fact => fact.Hours);
        double untracked = basis.Where(fact => fact.Issue is null).Sum(fact => fact.Hours);

        foreach (TimeMeasure measure in Measures)
        {
            cells[measure] = measure switch
            {
                TimeMeasure.Attended when Filter.Kind == AttentionKind.Machine => TimeCell.Blank,
                TimeMeasure.Attended when context.AttendedNotMeasured => new TimeCell(null, TimeLabels.NotMeasured),
                TimeMeasure.Attended => Hours(attended.Sum(fact => fact.Hours)),
                TimeMeasure.Machine when Filter.Kind == AttentionKind.Attended => TimeCell.Blank,
                TimeMeasure.Machine => Hours(machine.Sum(fact => fact.Hours)),
                TimeMeasure.Untracked => Hours(untracked),
                TimeMeasure.Coverage => basisHours > 0
                    ? Percent((basisHours - untracked) / basisHours * 100)
                    : TimeCell.Blank,
                TimeMeasure.Wall when Filter.Kind == AttentionKind.Attended => TimeCell.Blank,
                TimeMeasure.Wall => Hours(Union(machine)),
                TimeMeasure.Open => openSplit ? Hours(open.Sum(each => each.Worked.TotalHours)) : TimeCell.Blank,
                TimeMeasure.Cost => runsSplit && runs.Any(run => run.CostUsd is not null)
                    ? Money(runs.Where(run => run.CostUsd is not null).Sum(run => run.CostUsd!.Value))
                    : TimeCell.Blank,
                TimeMeasure.Tokens => runsSplit && runs.Count > 0 ? Count(runs.Sum(run => run.Tokens)) : TimeCell.Blank,
                _ => runsSplit && runs.Count > 0 ? Count(runs.Count) : TimeCell.Blank,
            };
        }

        return new TimeRow(level, path, cells, facts) { HasChildren = hasChildren, Runs = runs };
    }

    // The wall clock of a set of busy stretches: their union, so two sessions busy at once count once.
    private static double Union(List<TimeFact> machine)
    {
        TimeSpan total = TimeSpan.Zero;
        DateTimeOffset? from = null;
        DateTimeOffset to = default;

        foreach (TimeFact? fact in machine.OrderBy(fact => fact.Start))
        {
            if (from is null || fact.Start > to)
            {
                if (from is not null)
                {
                    total += to - from.Value;
                }

                from = fact.Start;
                to = fact.End;
            }
            else if (fact.End > to)
            {
                to = fact.End;
            }
        }

        if (from is not null)
        {
            total += to - from.Value;
        }

        return total.TotalHours;
    }

    private static TimeCell Hours(double hours) => new(hours, hours.ToString("0.00", CultureInfo.InvariantCulture));

    private static TimeCell Percent(double percent) => new(percent, percent.ToString("0", CultureInfo.InvariantCulture) + "%");

    private static TimeCell Money(decimal cost) => new((double)cost, cost.ToString("0.00", CultureInfo.InvariantCulture));

    private static TimeCell Count(long count) => new(count, count.ToString("0", CultureInfo.InvariantCulture));

    private sealed record Context(IReadOnlyList<TimeDimension> Levels, bool AttendedNotMeasured);
}
