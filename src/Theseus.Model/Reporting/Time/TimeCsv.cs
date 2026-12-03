using System.Text;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Export CSV: the current tab's rows exactly as shown. The caller writes it as UTF-8 with a byte-order mark
/// (<see cref="Encoding"/>) so Excel opens it cleanly (SUGGESTIONS.md section 2). Nothing here holds an opening prompt or
/// a transcript path.
/// </summary>
public static class TimeCsv
{
    /// <summary>UTF-8 with a byte-order mark.</summary>
    public static Encoding Encoding { get; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    /// <summary>The Summary tab.</summary>
    public static string Summary(TimeTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        StringBuilder text = new StringBuilder();
        Line(text, TimeColumns.SummaryHeadings(table));

        foreach (TimeRow row in TimeColumns.SummaryRows(table))
        {
            Line(text, TimeColumns.SummaryCells(table, row));
        }

        return text.ToString();
    }

    /// <summary>The Detailed tab, or any set of intervals.</summary>
    public static string Detail(IEnumerable<TimeFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        StringBuilder text = new StringBuilder();
        Line(text, TimeColumns.DetailHeadings);

        foreach (TimeFact fact in facts)
        {
            Line(text, TimeColumns.DetailCells(fact));
        }

        return text.ToString();
    }

    private static void Line(StringBuilder text, IEnumerable<string> cells)
    {
        text.AppendJoin(',', cells.Select(Quote)).Append("\r\n");
    }

    private static string Quote(string cell) =>
        cell.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : cell;
}
