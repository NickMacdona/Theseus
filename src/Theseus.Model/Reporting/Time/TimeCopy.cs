using System.Text;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Copy: the Summary as Markdown for a note, or tab-separated for pasting into a spreadsheet (SUGGESTIONS.md section 2).
/// Written from the same <see cref="TimeTable"/> as the screen and the exports.
/// </summary>
public static class TimeCopy
{
    /// <summary>A Markdown table, each level indented in the first column.</summary>
    public static string Markdown(TimeTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        StringBuilder text = new StringBuilder();
        string[] headings = ["Group", .. table.Measures.Select(TimeMeasures.Heading)];

        text.Append("| ").AppendJoin(" | ", headings).AppendLine(" |");
        text.Append('|').AppendJoin('|', headings.Select((_, index) => index == 0 ? "---" : "---:")).AppendLine("|");

        foreach (TimeRow row in TimeColumns.SummaryRows(table))
        {
            string label = row.IsTotal ? "**" + TimeLabels.Total + "**" : new string(' ', row.Level * 4) + Escape(row.Label);
            text.Append("| ").Append(label).Append(" | ")
                .AppendJoin(" | ", table.Measures.Select(measure => row[measure].Text)).AppendLine(" |");
        }

        return text.ToString();
    }

    /// <summary>Tab-separated, the same columns as the CSV.</summary>
    public static string TabSeparated(TimeTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        StringBuilder text = new StringBuilder();
        text.AppendJoin('\t', TimeColumns.SummaryHeadings(table)).Append("\r\n");

        foreach (TimeRow row in TimeColumns.SummaryRows(table))
        {
            text.AppendJoin('\t', TimeColumns.SummaryCells(table, row)).Append("\r\n");
        }

        return text.ToString();
    }

    private static string Escape(string label) => label.Replace("|", "\\|", StringComparison.Ordinal);
}
