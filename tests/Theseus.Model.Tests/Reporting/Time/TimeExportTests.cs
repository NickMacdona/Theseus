using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Reporting;
using Theseus.Model.Reporting.Time;
using static Theseus.Tests.Reporting.Time.TimeFixtures;

namespace Theseus.Tests.Reporting.Time;

[TestFixture]
public class TimeExportTests
{
    [Test]
    public void TheScreen_CsvExcelAndCopy_AllCarryTheSameQuerysFigures()
    {
        TimeTable table = Sample();
        List<IReadOnlyList<string>> expected = TimeColumns.SummaryRows(table).Select(row => TimeColumns.SummaryCells(table, row)).ToList();

        List<string[]> csv = TimeCsv.Summary(table).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Split(',')).ToList();
        List<string[]> tabbed = TimeCopy.TabSeparated(table).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Split('\t')).ToList();
        List<IReadOnlyList<string>> sheet = SummarySheet(table);
        string markdown = TimeCopy.Markdown(table);

        Assert.That(csv, Is.EqualTo(expected), "CSV");
        Assert.That(tabbed, Is.EqualTo(expected), "Copy, tab-separated");
        Assert.That(sheet, Is.EqualTo(expected), "the workbook's Summary sheet");
        Assert.That(expected.All(cells => cells.Skip(table.GroupBy.Count).All(cell => markdown.Contains(cell, StringComparison.Ordinal))), Is.True, "Copy, Markdown");
    }

    [Test]
    public void TheWorkbook_HasARowsTable_AnOutlinedSummary_AndAnAboutSheet()
    {
        using XLWorkbook book = Workbook(Sample(), TimeExcelGrain.DayPerCard);

        Assert.That(book.Worksheets.Select(sheet => sheet.Name), Is.EqualTo(new[] { "Summary", "Rows", "Runs", "About" }));
        Assert.That(book.Worksheet("Rows").Tables.Single().Name, Is.EqualTo(TimeExcel.RowsTableName));
        Assert.That(book.Worksheet("Summary").Row(3).OutlineLevel, Is.EqualTo(1), "a card row sits under its project");
        Assert.That(book.Worksheet("About").Cell(1, 1).GetString(), Is.EqualTo("Made"));
    }

    [Test]
    public void TheRowsSheet_ByDefault_HasOneRowPerDayPerCard()
    {
        using XLWorkbook book = Workbook(Sample(), TimeExcelGrain.DayPerCard);

        Assert.That(book.Worksheet("Rows").Tables.Single().DataRange.RowCount(), Is.EqualTo(2));
    }

    [Test]
    public void TheRowsSheet_AsIntervals_HasOneRowPerInterval()
    {
        TimeTable table = Sample();
        using XLWorkbook book = Workbook(table, TimeExcelGrain.Intervals);

        Assert.That(book.Worksheet("Rows").Tables.Single().DataRange.RowCount(), Is.EqualTo(table.Facts.Count));
    }

    [Test]
    public void AnEmptyRange_StillExportsAWorkingTable()
    {
        TimeTable table = Today([TimeDimension.Card]).Run(Data([]));

        using XLWorkbook book = Workbook(table, TimeExcelGrain.DayPerCard);

        Assert.That(book.Worksheet("Rows").Tables.Count(), Is.EqualTo(1));
    }

    [Test]
    public void TheWorkbook_LeavesOutTheRunsSheet_WhenNoLedgerColumnIsShown()
    {
        TimeTable table = Today([TimeDimension.Card], TimeMeasures.Default).Run(Data(Facts([Machine("cache", At(9), At(10))])));

        using XLWorkbook book = Workbook(table, TimeExcelGrain.DayPerCard);

        Assert.That(book.Worksheets.Select(sheet => sheet.Name), Does.Not.Contain("Runs"));
    }

    [Test]
    public void TheCsv_QuotesACellHoldingAComma()
    {
        TimeTable table = Today([TimeDimension.Card], TimeMeasures.Default)
            .Run(Data(TimeFactBuilder.Build([Machine("odd", At(9), At(10))], [], [], [Card("odd", "One, two")], _ => null, TimeZoneInfo.Utc, At(23))));

        Assert.That(TimeCsv.Summary(table), Does.Contain("\"One, two\""));
    }

    [Test]
    public void TheCsvEncoding_WritesAByteOrderMark_SoExcelReadsItAsUtf8()
    {
        Assert.That(TimeCsv.Encoding.GetPreamble(), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
    }

    [Test]
    public void WorklogText_GivesALinePerIssuePerDay_OnTheChosenClock_AndSaysWhatWasUnderNoIssue()
    {
        IReadOnlyList<TimeFact> facts = Facts([Machine("cache", At(9), At(12)), Attended("cache", At(9), At(10))], [Start("cache", "KITE-1", At(9)), Stop("cache", At(11))]);

        string text = WorklogText.For(facts, AttentionKind.Machine, attendedNotMeasured: false);

        Assert.That(text, Is.EqualTo("KITE-1\t2026-11-28\t2h\tmachine time; Cache spike\nNot under an issue: 1h machine time.\n".Replace("\n", Environment.NewLine, StringComparison.Ordinal)));
    }

    [Test]
    public void WorklogText_OnAttendedTime_SaysWhenItWasNotMeasured()
    {
        string text = WorklogText.For(Facts([Attended("cache", At(9), At(10))]), AttentionKind.Attended, attendedNotMeasured: true);

        Assert.That(text, Does.StartWith("Attended time is not measured over this range"));
    }

    [Test]
    public void TheOpenFigure_ForToday_IsTheOldDayReportsOwn()
    {
        SessionRun[] runs = new[]
        {
            new Theseus.Model.Domain.SessionRun(Guid.NewGuid(), "s1", "cache", @"C:\work", null, Theseus.Model.Domain.SessionLaunchMode.FirstRun, "p", "Cache spike",
                "#336699", At(9), At(11, 30), null, null, null, Theseus.Model.Domain.SessionExitReason.ClosedCleanly),
        };
        DateTimeOffset now = At(18);
        IReadOnlyList<DayReportEntry> old = Theseus.Model.Reporting.DayReport.For(Day, runs, BoardCards(), _ => false, _ => false, now);

        IReadOnlyList<OpenTime> open = OpenTimeBuilder.For(Day, Day, runs, BoardCards(), _ => false, now);
        TimeTable table = Today([TimeDimension.Card]).Run(Data([], open: open));

        Assert.That(table.Rows.Single()[TimeMeasure.Open].Value, Is.EqualTo(old.Single().Worked.TotalHours).Within(1e-9));
    }

    [Test]
    public void TheOpenFigure_IsBlank_WhenGroupedByIssue()
    {
        OpenTime[] open = new[] { new OpenTime("cache", "Cache spike", "atlas", "Dev", Day, TimeSpan.FromHours(2)) };

        TimeTable table = Today([TimeDimension.Issue]).Run(Data(Facts([Machine("cache", At(9), At(10))]), open: open));

        Assert.That(table.Rows.Single()[TimeMeasure.Open], Is.EqualTo(TimeCell.Blank));
    }

    [Test]
    public void TheCaveats_NameTheGapsInTheRange_AndThatCostIsHeadlessOnly()
    {
        TimeData data = Data(Facts([Machine("cache", At(9), At(10))]), [Run("cache", "Cache spike", At(9), At(10), 1m)]) with
        {
            Gaps = [new AttentionGap(At(12), At(13, 30), AttentionGap.SamplerGap)],
        };

        IReadOnlyList<string> lines = TimeCaveats.For(data, Today([TimeDimension.Card]).Run(data));

        Assert.That(lines, Does.Contain("1 gap not measured (1.5 h)"));
        Assert.That(lines, Does.Contain("Cost: headless runs only, since 28 Nov 2026"));
    }

    private static TimeTable Sample()
    {
        IReadOnlyList<TimeFact> facts = Facts(
            [Machine("cache", At(9), At(12)), Machine("auth", At(10), At(11), session: "s2"), Attended("cache", At(9), At(9, 45))],
            [Start("cache", "KITE-1", At(9))]);

        return Today([TimeDimension.Project, TimeDimension.Card]).Run(Data(facts, [Run("cache", "Cache spike", At(9), At(12), 0.42m)]));
    }

    private static XLWorkbook Workbook(TimeTable table, TimeExcelGrain grain)
    {
        MemoryStream stream = new MemoryStream();
        TimeExcel.Write(table, table.Facts, grain, ["a caveat"], At(18), stream);
        stream.Position = 0;

        return new XLWorkbook(stream);
    }

    // The Summary sheet's cells as the screen would show them: numbers formatted as the table formats them.
    private static List<IReadOnlyList<string>> SummarySheet(TimeTable table)
    {
        using XLWorkbook book = Workbook(table, TimeExcelGrain.DayPerCard);
        IXLWorksheet sheet = book.Worksheet("Summary");
        int labels = TimeColumns.SummaryHeadings(table).Count - table.Measures.Count;
        List<IReadOnlyList<string>> rows = new List<IReadOnlyList<string>>();

        for (int line = 2; !sheet.Row(line).IsEmpty(); line++)
        {
            List<string> cells = new List<string>();

            for (int column = 1; column <= labels + table.Measures.Count; column++)
            {
                IXLCell cell = sheet.Cell(line, column);
                TimeMeasure? measure = column > labels ? table.Measures[column - labels - 1] : (TimeMeasure?)null;

                cells.Add(cell.Value.IsNumber && measure is { } shown ? Format(shown, cell.GetDouble()) : cell.GetString());
            }

            rows.Add(cells);
        }

        return rows;
    }

    private static string Format(TimeMeasure measure, double value) => measure switch
    {
        TimeMeasure.Coverage => value.ToString("0", CultureInfo.InvariantCulture) + "%",
        TimeMeasure.Tokens or TimeMeasure.Runs => value.ToString("0", CultureInfo.InvariantCulture),
        _ => value.ToString("0.00", CultureInfo.InvariantCulture),
    };
}
