using System.Globalization;
using ClosedXML.Excel;
using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Export to Excel, with ClosedXML (MIT; not EPPlus, whose licence is noncommercial): a Summary sheet with outline rows, a
/// Rows sheet that is a real Excel Table for the owner to pivot himself, a Runs sheet when cost is shown, and an About
/// sheet (SUGGESTIONS.md section 2; decision 18). Theseus builds no pivot tables, and nothing written holds an opening
/// prompt or a transcript path.
/// </summary>
public static class TimeExcel
{
    /// <summary>The Rows sheet's table, by name, for a pivot to point at.</summary>
    public const string RowsTableName = "TimeRows";

    /// <summary>Writes the workbook to a stream.</summary>
    /// <param name="table">The query's result, the same one the screen shows.</param>
    /// <param name="facts">The intervals the Rows sheet holds: the whole table's, or only the ticked rows'.</param>
    /// <param name="grain">A row per day per card, or per raw interval.</param>
    /// <param name="about">The status bar's caveats.</param>
    /// <param name="made">When the export was made.</param>
    /// <param name="output">Where to write.</param>
    public static void Write(
        TimeTable table, IReadOnlyList<TimeFact> facts, TimeExcelGrain grain, IReadOnlyList<string> about, DateTimeOffset made, Stream output)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(about);
        ArgumentNullException.ThrowIfNull(output);

        using XLWorkbook book = new XLWorkbook();

        Summary(book.AddWorksheet("Summary"), table);
        Rows(book.AddWorksheet("Rows"), facts, grain);

        if (table.Measures.Any(measure => measure is TimeMeasure.Cost or TimeMeasure.Tokens or TimeMeasure.Runs))
        {
            Runs(book.AddWorksheet("Runs"), table.Runs);
        }

        About(book.AddWorksheet("About"), table, grain, about, made);
        book.SaveAs(output);
    }

    private static void Summary(IXLWorksheet sheet, TimeTable table)
    {
        IReadOnlyList<string> headings = TimeColumns.SummaryHeadings(table);
        int labelColumns = headings.Count - table.Measures.Count;

        for (int column = 0; column < headings.Count; column++)
        {
            sheet.Cell(1, column + 1).Value = headings[column];
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
        int line = 2;

        foreach (TimeRow row in TimeColumns.SummaryRows(table))
        {
            IReadOnlyList<string> cells = TimeColumns.SummaryCells(table, row);

            for (int column = 0; column < labelColumns; column++)
            {
                sheet.Cell(line, column + 1).Value = cells[column];
            }

            for (int index = 0; index < table.Measures.Count; index++)
            {
                IXLCell cell = sheet.Cell(line, labelColumns + index + 1);
                TimeCell value = row[table.Measures[index]];

                if (value.Value is { } number)
                {
                    cell.Value = Math.Round(number, 4);
                    cell.Style.NumberFormat.Format = table.Measures[index] switch
                    {
                        TimeMeasure.Coverage => "0\"%\"",
                        TimeMeasure.Tokens or TimeMeasure.Runs => "0",
                        _ => "0.00",
                    };
                }
                else
                {
                    cell.Value = value.Text;
                }
            }

            if (row.IsTotal)
            {
                sheet.Row(line).Style.Font.Bold = true;
            }
            else if (row.Level > 0)
            {
                sheet.Row(line).OutlineLevel = row.Level;
            }

            line++;
        }

        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();
    }

    private static void Rows(IXLWorksheet sheet, IReadOnlyList<TimeFact> facts, TimeExcelGrain grain)
    {
        List<string> headings;
        List<object?[]> rows;

        if (grain == TimeExcelGrain.Intervals)
        {
            headings = ["Start", "End", "Day", "Week", "Clock", "Project", "Area", "Card", "Work item", "Stage", "Jira issue", "Hours", "Filed", "Seen in"];
            rows =
            [
                .. facts.OrderBy(fact => fact.Start).Select(fact => new object?[]
                {
                    fact.Start.DateTime, fact.End.ToOffset(fact.Start.Offset).DateTime, fact.Day.ToDateTime(TimeOnly.MinValue), fact.Week,
                    fact.Kind.ToString(), fact.Project ?? TimeLabels.NoProject, fact.Area ?? string.Empty, fact.CardTitle,
                    fact.WorkItem ?? string.Empty, fact.Stage ?? string.Empty, fact.Issue ?? TimeLabels.NoIssue, Math.Round(fact.Hours, 4),
                    fact.Attribution == TimeAttribution.Recorded ? "recorded" : "inferred", fact.Source ?? string.Empty,
                }),
            ];
        }
        else
        {
            headings = ["Day", "Week", "Project", "Area", "Card", "Attended h", "Machine h", "Untracked machine h", "Jira issues"];
            rows =
            [
                .. facts.GroupBy(fact => (fact.Day, fact.Card))
                    .OrderBy(group => group.Key.Day).ThenBy(group => group.First().CardTitle, StringComparer.OrdinalIgnoreCase)
                    .Select(group =>
                    {
                        TimeFact first = group.First();

                        return new object?[]
                        {
                            group.Key.Day.ToDateTime(TimeOnly.MinValue), first.Week, first.Project ?? TimeLabels.NoProject, first.Area ?? string.Empty,
                            first.CardTitle,
                            Math.Round(group.Where(fact => fact.Kind == AttentionKind.Attended).Sum(fact => fact.Hours), 4),
                            Math.Round(group.Where(fact => fact.Kind == AttentionKind.Machine).Sum(fact => fact.Hours), 4),
                            Math.Round(group.Where(fact => fact.Kind == AttentionKind.Machine && fact.Issue is null).Sum(fact => fact.Hours), 4),
                            string.Join(", ", group.Select(fact => fact.Issue).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)),
                        };
                    }),
            ];
        }

        WriteTable(sheet, headings, rows, RowsTableName);
    }

    private static void Runs(IXLWorksheet sheet, IReadOnlyList<RunFact> runs)
    {
        List<string> headings = ["Started", "Ended", "Day", "Project", "Card", "Work item", "Outcome", "Cost $", "Tokens"];
        List<object?[]> rows =
        [
            .. runs.OrderBy(run => run.Start).Select(run => new object?[]
            {
                run.Start.DateTime, run.End.DateTime, run.Day.ToDateTime(TimeOnly.MinValue), run.Project ?? TimeLabels.NoProject, run.CardTitle,
                run.WorkItem ?? string.Empty, run.Outcome, run.CostUsd is { } cost ? (double)cost : null, run.Tokens,
            }),
        ];

        WriteTable(sheet, headings, rows, "TimeRuns");
    }

    private static void About(IXLWorksheet sheet, TimeTable table, TimeExcelGrain grain, IReadOnlyList<string> about, DateTimeOffset made)
    {
        TimeFilter filter = table.Query.Filter;
        List<(string Name, string Value)> lines =
        [
            ("Made", made.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)),
            ("Range", filter.Range.Label),
            ("Project", filter.Project ?? "All"),
            ("Card", filter.Card ?? "All"),
            ("Clock", filter.Kind?.ToString() ?? "Both"),
            ("Grouped by", table.GroupBy.Count == 0 ? "Nothing" : string.Join(", then ", table.GroupBy.Select(TimeQuery.NameOf))),
            ("Rows sheet", grain == TimeExcelGrain.Intervals ? "One row per interval" : "One row per day per card"),
            (string.Empty, string.Empty),
            .. table.Measures.Select(measure => (TimeMeasures.Heading(measure), TimeMeasures.Definition(measure))),
            (string.Empty, string.Empty),
            .. about.Select(line => ("Note", line)),
            ("Note", "Attended and machine time are never added together."),
        ];

        for (int index = 0; index < lines.Count; index++)
        {
            sheet.Cell(index + 1, 1).Value = lines[index].Name;
            sheet.Cell(index + 1, 2).Value = lines[index].Value;
        }

        sheet.Column(1).Style.Font.Bold = true;
        sheet.Column(1).AdjustToContents();
        sheet.Column(2).Width = 110;
        sheet.Column(2).Style.Alignment.WrapText = true;
    }

    private static void WriteTable(IXLWorksheet sheet, List<string> headings, List<object?[]> rows, string name)
    {
        for (int column = 0; column < headings.Count; column++)
        {
            sheet.Cell(1, column + 1).Value = headings[column];
        }

        for (int line = 0; line < rows.Count; line++)
        {
            for (int column = 0; column < headings.Count; column++)
            {
                IXLCell cell = sheet.Cell(line + 2, column + 1);

                switch (rows[line][column])
                {
                    case DateTime moment:
                        cell.Value = moment;
                        cell.Style.NumberFormat.Format = moment.TimeOfDay == TimeSpan.Zero ? "yyyy-mm-dd" : "yyyy-mm-dd hh:mm:ss";
                        break;
                    case double number:
                        cell.Value = number;
                        break;
                    case long count:
                        cell.Value = count;
                        break;
                    case string text:
                        cell.Value = text;
                        break;
                    default:
                        cell.Value = Blank.Value;
                        break;
                }
            }
        }

        // A table needs at least one data row, so an empty export carries one blank row rather than no table at all.
        int last = Math.Max(rows.Count, 1) + 1;
        sheet.Range(1, 1, last, headings.Count).CreateTable(name);
        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();
    }
}
