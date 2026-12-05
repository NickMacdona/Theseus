using Theseus.App.ViewModels;
using Theseus.Model.Reporting;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// 1.10, criteria 1, 3, 19, 20 and 23: the standup window opens on today, steps a working day at a time and never past
/// today, shows a tab per project, copies the tab shown, and exports only when asked, to the file chosen.
/// </summary>
[TestFixture]
public class StandupViewModelTests
{
    private static readonly DateTimeOffset Friday = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private List<DateOnly> _built = [];
    private List<string> _copied = [];
    private List<(string Path, string Text)> _written = [];
    private List<string> _revealed = [];
    private List<string> _opened = [];
    private string? _chosen;
    private string? _suggested;

    [SetUp]
    public void SetUp()
    {
        _built = [];
        _copied = [];
        _written = [];
        _revealed = [];
        _opened = [];
        _chosen = null;
        _suggested = null;
    }

    [Test]
    public async Task Open_BuildsToday_AndShowsIt()
    {
        StandupViewModel model = Model();

        await model.OpenAsync();

        Assert.Multiple(() =>
        {
            Assert.That(model.IsOpen, Is.True);
            Assert.That(_built, Is.EqualTo(new[] { new DateOnly(2026, 11, 27) }));
            Assert.That(model.Day, Is.EqualTo("Friday 27 November"));
            Assert.That(model.Since, Is.EqualTo("Since Thursday 26 November 00:00, up to 09:00 today."));
        });
    }

    [Test]
    public async Task Next_IsUnavailableOnToday_AndPreviousStepsAWorkingDay()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();

        Assert.That(model.NextCommand.CanExecute(null), Is.False);

        await model.PreviousAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_built[^1], Is.EqualTo(new DateOnly(2026, 11, 26)));
            Assert.That(model.NextCommand.CanExecute(null), Is.True);
        });
    }

    [Test]
    public async Task TheTabs_AreAll_EachProjectInTheReport_AndSummary()
    {
        StandupViewModel model = Model();

        await model.OpenAsync();

        Assert.Multiple(() =>
        {
            Assert.That(model.Tabs.Select(tab => tab.Label), Is.EqualTo(new[] { "All", "Fixing Bugs", "The Tool", "Summary" }));
            Assert.That(model.Tabs[0].IsSelected, Is.True);
        });
    }

    [Test]
    public async Task ATab_ShowsOnlyItsProject()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();

        model.SelectTabCommand.Execute(model.Tabs[2]);

        Assert.Multiple(() =>
        {
            Assert.That(model.Rows.Select(row => row.Text), Has.Some.EqualTo("THE TOOL"));
            Assert.That(model.Rows.Select(row => row.Text), Has.None.EqualTo("FIXING BUGS"));
        });
    }

    [Test]
    public async Task EveryRow_CarriesItsSource_AsItsTooltip()
    {
        StandupViewModel model = Model();

        await model.OpenAsync();

        Assert.That(model.Rows.Where(row => string.IsNullOrWhiteSpace(row.Source)).Select(row => row.Text), Is.Empty);
    }

    [Test]
    public async Task AHeading_LinksItsItem()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();

        StandupRow heading = model.Rows.Single(row => row.Kind == StandupRowKind.Item && row.Url is not null);
        model.OpenLinkCommand.Execute(heading.Url);

        Assert.Multiple(() =>
        {
            Assert.That(heading.LinkText, Is.EqualTo("ABC-1"));
            Assert.That(heading.Text, Is.EqualTo(": The list leaks"));
            Assert.That(_opened, Is.EqualTo(new[] { "https://example.atlassian.net/browse/ABC-1" }));
        });
    }

    [Test]
    public async Task Copy_CopiesTheTabShown_AsText()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();
        model.SelectTabCommand.Execute(model.Tabs[^1]);

        model.CopyCommand.Execute(null);

        Assert.That(_copied.Single(), Is.EqualTo(StandupText.OfSummary(Report(new DateOnly(2026, 11, 27)))));
    }

    [Test]
    public async Task Export_WritesMarkdown_ToTheFileChosen_SuggestingTheReportsFolder()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();
        _chosen = @"C:\Reports\standup-2026-11-27.md";

        model.ExportCommand.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(_suggested, Is.EqualTo("standup-2026-11-27.md"));
            Assert.That(_written.Single().Path, Is.EqualTo(_chosen));
            Assert.That(_written.Single().Text, Is.EqualTo(StandupMarkdown.Of(Report(new DateOnly(2026, 11, 27)))));
        });
    }

    [Test]
    public async Task Export_AsText_WritesTheCopiedText()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();
        _chosen = @"C:\Reports\standup.txt";

        model.ExportCommand.Execute(null);

        Assert.That(_written.Single().Text, Is.EqualTo(StandupText.Of(Report(new DateOnly(2026, 11, 27)))));
    }

    [Test]
    public async Task NothingIsWritten_UnlessExportIsPressed_AndAChoiceMade()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();
        await model.LoadAsync(new DateOnly(2026, 11, 27));

        model.ExportCommand.Execute(null);

        Assert.That(_written, Is.Empty);
    }

    [Test]
    public async Task AFailedRead_SaysSo_AndKeepsTheDayItsRowsAreFor()
    {
        bool failing = false;
        StandupViewModel model = new StandupViewModel(day => () => failing ? throw new IOException("the log is locked") : Report(day),
            new StandupActions(_ => { }, _ => null, (_, _) => { }, _ => { }, _ => { }), () => Friday, TimeZoneInfo.Utc);
        await model.OpenAsync();
        failing = true;

        await model.PreviousAsync();

        Assert.Multiple(() =>
        {
            Assert.That(model.Day, Is.EqualTo("Friday 27 November"));
            Assert.That(model.Status, Does.Contain("the log is locked"));
            Assert.That(model.IsBusy, Is.False);
        });
    }

    [Test]
    public async Task OpeningAgain_RaisesTheWindow_AndReadsAgain()
    {
        StandupViewModel model = Model();
        await model.OpenAsync();
        List<string> raised = [];
        model.PropertyChanged += (_, changed) => raised.Add(changed.PropertyName!);

        await model.OpenAsync();

        Assert.Multiple(() =>
        {
            Assert.That(raised, Does.Contain(nameof(StandupViewModel.IsOpen)));
            Assert.That(_built, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void OpenFolder_OpensTheReportsFolder()
    {
        Model().OpenFolderCommand.Execute(null);

        Assert.That(_revealed.Single(), Does.EndWith(Path.Combine("Theseus", "Reports")));
    }

    private StandupViewModel Model() =>
        new(day => () =>
            {
                _built.Add(day);

                return Report(day);
            },
            new StandupActions(_copied.Add, suggested =>
                {
                    _suggested = suggested;

                    return _chosen;
                },
                (path, text) => _written.Add((path, text)), _revealed.Add, _opened.Add),
            () => Friday, TimeZoneInfo.Utc);

    private static StandupReport Report(DateOnly day) =>
        new(StandupDay.For(day, Friday, TimeZoneInfo.Utc), TimeZoneInfo.Utc,
        [
            new StandupProject("bugs", "Fixing Bugs",
            [
                new StandupItem(new StandupHeading("ABC-1", "The list leaks", "https://example.atlassian.net/browse/ABC-1", "work-items.json: ABC-1"),
                    new StandupLine("Now: at Fix, stopped.", "board"), [],
                    [new StandupPart("fix", null, [new StandupLine("Worked on from 14:16 to 15:47.", "work.jsonl")])], Friday),
            ], [], [new StandupLine("Fixing Bugs: 1 of 2 objectives met.", "project.md")]),
            new StandupProject("tool", "The Tool",
            [
                new StandupItem(new StandupHeading("PR 3", "The kanban", null, "work-items.json: PR 3"), null, [],
                    [new StandupPart("t1", null, [new StandupLine("Spec accepted at 21:52.", "piece-events.jsonl")])], Friday),
            ], [], [new StandupLine("The Tool: 4 of 27 objectives met.", "project.md")]),
        ], []);
}
