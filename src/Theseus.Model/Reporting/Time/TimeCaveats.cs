using System.Globalization;
using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// What the status bar and the About sheet say about the figures: the data loaded, coverage, the gaps not measured and
/// the fixed caveats, in plain words (SUGGESTIONS.md section 2, mock-up's status bar).
/// </summary>
public static class TimeCaveats
{
    /// <summary>The lines, in the order shown.</summary>
    public static IReadOnlyList<string> For(TimeData data, TimeTable table)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(table);

        List<string> lines = new List<string>();
        TimeRange range = table.Query.Filter.Range;

        if (data.Facts.Count > 0)
        {
            lines.Add($"Data {Day(data.Facts.Min(fact => fact.Day))} to {Day(data.Facts.Max(fact => fact.Day))}");
        }
        else
        {
            lines.Add("No time recorded yet");
        }

        if (table.Total[TimeMeasure.Coverage] is { Value: not null } coverage)
        {
            lines.Add($"Coverage {coverage.Text}");
        }

        DateTimeOffset from = new DateTimeOffset(range.First.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        DateTimeOffset to = new DateTimeOffset(range.Last.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(1);
        List<AttentionGap> gaps = data.Gaps.Where(gap => gap.To > from && gap.From < to).ToList();
        double gapHours = gaps.Sum(gap => gap.Length.TotalHours);
        lines.Add(gaps.Count switch
        {
            0 => "No gaps not measured",
            1 => $"1 gap not measured ({gapHours.ToString("0.0", CultureInfo.InvariantCulture)} h)",
            _ => $"{gaps.Count} gaps not measured ({gapHours.ToString("0.0", CultureInfo.InvariantCulture)} h)",
        });

        if (table.AttendedNotMeasured)
        {
            lines.Add("Attended time: not measured from late October (ISO week 44) until two weeks after Theseus counted its own windows");
        }

        lines.Add(data.Runs.Count > 0
            ? $"Cost: headless runs only, since {Day(data.Runs.Min(run => run.Day))}"
            : "Cost: no headless runs recorded");

        lines.AddRange(MethodBreaks.Spanned(from, to, data.Breaks));

        return lines;
    }

    private static string Day(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
