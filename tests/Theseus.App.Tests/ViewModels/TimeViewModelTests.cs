using Theseus.App.ViewModels;
using Theseus.Model.Reporting.Time;
using Theseus.Tests.Windows;

namespace Theseus.Tests.ViewModels;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class TimeViewModelTests
{
    [Test]
    public void TheScreen_ShowsTheQuerysRows_InOrder_WithTheTotalLast()
    {
        TimeViewModel model = SecondaryWindows.Time();

        Assert.That(model.Rows.Select(row => row.Label),
            Is.EqualTo(model.Table!.Rows.Select(row => row.Label).Append(TimeLabels.Total)));
        Assert.That(model.Rows[^1]["Machine"], Is.EqualTo(model.Table.Total[TimeMeasure.Machine].Text));
    }

    [Test]
    public void TickingAGroup_TicksEveryRowUnderIt()
    {
        TimeViewModel model = SecondaryWindows.Time();
        TimeRowViewModel project = model.Rows.First(row => row.Label == "atlas");

        project.IsTicked = true;

        Assert.That(project.Children.Select(child => child.IsTicked), Is.All.True);
        Assert.That(model.TickedFacts(), Is.EquivalentTo(project.Row.Facts));
    }

    [Test]
    public void CommandsOnTickedRows_AreDisabled_UntilARowIsTicked()
    {
        TimeViewModel model = SecondaryWindows.Time();

        Assert.That(model.ShowIntervalsCommand.CanExecute(null), Is.False);

        model.Rows[0].IsTicked = true;

        Assert.That(model.ShowIntervalsCommand.CanExecute(null), Is.True);
    }

    [Test]
    public void DrillingIntoARow_ShowsItsIntervals_OnTheDetailedTab()
    {
        TimeViewModel model = SecondaryWindows.Time();
        TimeRowViewModel card = model.Rows.First(row => row.Label == "Auth research");

        model.DrillInto(card);

        Assert.That(model.IsDetailed, Is.True);
        Assert.That(model.Details.Select(row => row.Fact), Is.EquivalentTo(card.Row.Facts));
    }

    [Test]
    public void CopyAsWorklogText_IsAChoiceOfClockEachTime_AndGoesToTheClipboard()
    {
        TimeViewModel model = SecondaryWindows.Time();
        string? copied = null;
        model.SetClipboard = text => copied = text;
        model.Rows.First(row => row.Label == "Cache spike").IsTicked = true;

        model.CopyWorklogMachineCommand.Execute(null);

        Assert.That(copied, Does.StartWith("KITE-1\t2026-11-28\t3h\tmachine time"));
    }

    [Test]
    public void TheColumnChooser_AddsAColumn_InItsPlace()
    {
        TimeViewModel model = SecondaryWindows.Time();

        model.ToggleMeasureCommand.Execute(TimeMeasure.Wall);

        Assert.That(model.Measures, Is.EqualTo(new[] { TimeMeasure.Attended, TimeMeasure.Machine, TimeMeasure.Untracked, TimeMeasure.Coverage, TimeMeasure.Wall }));
        Assert.That(model.Table!.Measures, Does.Contain(TimeMeasure.Wall), "the query is run again with it");
    }

    [Test]
    public void TheFilterBar_SwitchesTheClock_AndTheQueryFollows()
    {
        TimeViewModel model = SecondaryWindows.Time();

        model.IsAttendedOnly = true;

        Assert.That(model.Table!.Query.Filter.Kind, Is.EqualTo(Theseus.Model.Attention.AttentionKind.Attended));
    }

    [Test]
    public void Previous_StepsTheRangeBackADay()
    {
        TimeViewModel model = SecondaryWindows.Time();

        model.PreviousCommand.Execute(null);

        Assert.That(model.Table!.Query.Filter.Range.First, Is.EqualTo(Reporting.Time.TimeFixtures.Day.AddDays(-1)));
    }

    [Test]
    public void ExportCsv_WritesTheSummaryAsShown_WithAByteOrderMark()
    {
        TimeViewModel model = SecondaryWindows.Time();
        string path = Path.Combine(Path.GetTempPath(), "theseus-time-" + Guid.NewGuid().ToString("N") + ".csv");
        model.AskSavePath = (_, _) => path;

        try
        {
            model.ExportCsvCommand.Execute(null);

            byte[] bytes = File.ReadAllBytes(path);
            Assert.That(bytes.Take(3), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
            Assert.That(File.ReadAllText(path), Is.EqualTo(TimeCsv.Summary(model.Table!)));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
