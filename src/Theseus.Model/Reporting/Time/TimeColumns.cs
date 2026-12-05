using System.Globalization;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// The rows of the two tabs as plain columns of text, the shape CSV, Copy and the workbook's Summary sheet share, so a
/// change of heading or order reaches every one of them (SUGGESTIONS.md section 2).
/// </summary>
public static class TimeColumns
{
    /// <summary>The Detailed tab's headings.</summary>
    public static IReadOnlyList<string> DetailHeadings { get; } =
        ["Start", "End", "Minutes", "Clock", "Day", "Project", "Card", "Work item", "Stage", "Jira issue", "Filed"];

    /// <summary>The Summary's headings: one per level of grouping, then one per measure.</summary>
    public static IReadOnlyList<string> SummaryHeadings(TimeTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        IReadOnlyList<string> labels = table.GroupBy.Count == 0 ? ["Group"] : [.. table.GroupBy.Select(TimeQuery.NameOf)];

        return [.. labels, .. table.Measures.Select(TimeMeasures.Heading)];
    }

    /// <summary>One Summary row: its label in its own level's column, then its figures as shown.</summary>
    public static IReadOnlyList<string> SummaryCells(TimeTable table, TimeRow row)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(row);

        int levels = Math.Max(table.GroupBy.Count, 1);
        IEnumerable<string> labels = Enumerable.Range(0, levels)
            .Select(index => index == Math.Max(row.Level, 0) ? row.Label : string.Empty);

        return [.. labels, .. table.Measures.Select(measure => row[measure].Text)];
    }

    /// <summary>Every Summary row then the total, as shown.</summary>
    public static IEnumerable<TimeRow> SummaryRows(TimeTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        return [.. table.Rows, table.Total];
    }

    /// <summary>One interval as the Detailed tab shows it.</summary>
    public static IReadOnlyList<string> DetailCells(TimeFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);

        TimeSpan offset = fact.Start.Offset;

        return
        [
            fact.Start.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
            fact.End.ToOffset(offset).ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
            (fact.Hours * 60).ToString("0.0", CultureInfo.InvariantCulture),
            fact.Kind.ToString(),
            fact.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            fact.Project ?? TimeLabels.NoProject,
            fact.CardTitle,
            fact.WorkItem ?? string.Empty,
            fact.Stage ?? string.Empty,
            fact.Issue ?? TimeLabels.NoIssue,
            fact.Attribution == TimeAttribution.Recorded ? "recorded" : "inferred",
        ];
    }
}
