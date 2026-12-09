using Theseus.App.Features.Time;
using Theseus.Core.AgentTime;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;

namespace Theseus.Tests.AgentTime;

/// <summary>What the owner sees, as view models over the real logic, with no window.</summary>
[TestFixture]
public class TimeViewModelTests
{
    private const string Builder = "a1a1a1a1a1a1a1a1a";
    private const string Reader = "c3c3c3c3c3c3c3c3c";

    private TimeBed _bed = null!;
    private Workstream _card = null!;
    private Requests _refresh = null!;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new TimeBed();
        _card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");
        _refresh = new Requests();
        _bed.Clock.UtcNow = TimeLines.At(120);

        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(60, 60));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder, null, true,
            TimeLines.Prompt(5), TimeLines.Assistant(6, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(35));
        _bed.WriteSubAgent(TimeBed.SessionA, Reader, null, true,
            TimeLines.Prompt(5), TimeLines.Assistant(6, ("Read", "<root>/a.cs", null)), TimeLines.ToolResult(15));

        await _bed.FiguresAsync(_card);
    }

    [TearDown]
    public async Task TearDown() => await _bed.DisposeAsync();

    [Test]
    public async Task Badge_ShowsTodayAndTotalAgainstTheEstimateAndTurnsOverWhenPastIt()
    {
        TimeBadge? none = TimeBadge.From(await _bed.FiguresAsync(_card));

        await _bed.Service.SetEstimateAsync(TimeBed.Card, 8, CancellationToken.None);
        TimeBadge? under = TimeBadge.From(await _bed.FiguresAsync(_card));

        await _bed.Service.SetEstimateAsync(TimeBed.Card, 1, CancellationToken.None);
        TimeBadge? over = TimeBadge.From(await _bed.FiguresAsync(_card));

        Assert.Multiple(() =>
        {
            Assert.That((none?.Text, none?.IsOver), Is.EqualTo(("1h 30m today, 1h 30m", (bool?)false)));
            Assert.That((under?.Text, under?.IsOver), Is.EqualTo(("1h 30m today, 1h 30m / 8h", (bool?)false)));
            Assert.That((over?.Text, over?.IsOver, over?.IsMeasuring), Is.EqualTo(("1h 30m today, 1h 30m / 1h", (bool?)true, (bool?)false)));
            Assert.That(over?.ToolTip, Does.Contain("Estimate 1h: 30m over."));
        });
    }

    [Test]
    public async Task Badge_IsEqualFromOneRefreshToTheNextWhenNothingChanged()
    {
        TimeBadge? first = TimeBadge.From(await _bed.FiguresAsync(_card));
        TimeBadge? second = TimeBadge.From(await _bed.FiguresAsync(_card));

        Assert.That(second, Is.EqualTo(first).And.Not.SameAs(first));
    }

    [Test]
    public async Task Badge_SaysMeasuringWhileCatchingUpAndIsAbsentForACardWithNothing()
    {
        CardTimeFigures figures = await _bed.FiguresAsync(_card);
        TimeBadge? measuring = TimeBadge.From(figures with { Measuring = true, Progress = "measuring: 0 of 2 session(s), 1.5 MB read" });
        TimeBadge? nothing = TimeBadge.From(figures with { AgentTotalSeconds = 0, AgentTodaySeconds = 0 });

        Assert.That((measuring?.Text, measuring?.IsMeasuring), Is.EqualTo(("measuring", (bool?)true)));
        Assert.That(measuring?.ToolTip, Does.Contain("0 of 2 session(s)"));
        Assert.That(nothing, Is.Null);
    }

    [Test]
    public async Task Participant_SetsABadgePerCardAndClearsItForACardWithNothing()
    {
        Workstream empty = TimeBed.CardOf("empty-card", null);
        TimeParticipant participant = new(_bed.Service, Section(), Panel(PackBinding.None.Instance, null));
        Surface surface = new();

        (await participant.GatherAsync(new BoardSnapshot([_card, empty], [], _bed.Clock.UtcNow), CancellationToken.None))(surface);

        Assert.That(surface.Facets.Select(facet => (facet.Card, facet.Facet.Slot, ((TimeBadge)facet.Facet.ViewModel).Text)),
            Is.EqualTo(new[] { (TimeBed.Card, TimeParticipant.BadgeSlot, "1h 30m today, 1h 30m") }));
        Assert.That(surface.Cleared, Is.EqualTo(new[] { ("empty-card", TimeParticipant.BadgeSlot) }));
        Assert.That(participant.MinimumInterval, Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    [Test]
    public async Task Section_ShowsBothFiguresTheTicketAndEverySourceWithWhy()
    {
        TimeSectionViewModel section = Section();

        await section.ShowAsync(TimeBed.Card);

        Assert.Multiple(() =>
        {
            Assert.That(section.Agent, Is.EqualTo("Agent time: 1h 30m today, 1h 30m in total"));
            Assert.That(section.Attended, Is.EqualTo("Attended time: 0s today, 0s in total"));
            Assert.That(section.Difference, Is.EqualTo("No estimate."));
            Assert.That(section.TicketNow, Is.EqualTo("Time goes to KEY-1 (the card's first issue key)."));
            Assert.That(section.TicketHistory.Cast<TimeTicketRow>().Select(row => row.Text),
                Is.EqualTo(new[] { "KEY-1 for everything until the next change (the card's first issue key)" }));
            Assert.That(section.Sources.Cast<TimeSourceRow>().Select(row => (row.Title, row.Time, row.Counted, row.Why)), Is.EqualTo(new[]
            {
                ("Session aaaaaaaa", "1h", "counted", "2026-03-10 09:00 to 2026-03-10 10:00"),
                ($"Sub-agent general-purpose: Agent {Builder}", "30m", "counted in addition", "wrote a file: Write <root>/a.cs"),
                ($"Sub-agent general-purpose: Agent {Reader}", "10m", "not counted separately", AgentTimeRules.NotCountedReason),
            }));
        });
    }

    [Test]
    public async Task BadgeSectionAndPanel_ShowExcludedSilencesWithTheirSizeAsAProblem()
    {
        const string Stalled = "e5e5e5e5e5e5e5e5e";
        _bed.WriteSubAgent(TimeBed.SessionA, Stalled, null, true,
            TimeLines.Prompt(10), TimeLines.Assistant(11, ("Write", "<root>/b.cs", null)), TimeLines.ToolResult(100), TimeLines.Assistant(102));
        CardTimeFigures figures = await _bed.FiguresAsync(_card);
        TimeSectionViewModel section = Section();
        TimePanelViewModel panel = Panel(PackBinding.None.Instance, null);

        await section.ShowAsync(TimeBed.Card);
        panel.Apply(await panel.GatherAsync(CancellationToken.None));
        TimeBadge? badge = TimeBadge.From(figures);

        Assert.Multiple(() =>
        {
            Assert.That((badge?.Text, badge?.HasSilences), Is.EqualTo(("1h 33m today, 1h 33m | ! 1 silence 1h 29m", (bool?)true)));
            Assert.That(badge?.ToolTip, Does.Contain("1 silence over 1h excluded: 1h 29m; none of it is counted."));
            Assert.That(section.Silences, Is.EqualTo("1 silence over 1h excluded: 1h 29m"));
            Assert.That(section.SilenceRows.Cast<TimeSilenceRow>().Select(row => row.Text), Is.EqualTo(new[]
            {
                $"Sub-agent general-purpose: Agent {Stalled}: from 2026-03-10 09:11, 1h 29m",
            }));
            Assert.That(section.Sources.Cast<TimeSourceRow>().Select(row => row.Time),
                Does.Contain("3m, 1 silence excluded: 1h 29m"));
            Assert.That(panel.Rows.Cast<TimeDayRow>().Single().Excluded, Is.EqualTo("1 silence 1h 29m"));
            Assert.That(panel.Summary, Does.EndWith("Silences over the limit excluded: 1h 29m, never in agent time."));
        });
    }

    [Test]
    public async Task Section_SavesAnEstimateAndShowsTheDifference()
    {
        TimeSectionViewModel section = Section();
        await section.ShowAsync(TimeBed.Card);

        section.EstimateText = "2.5";
        await section.SaveEstimateCommand.ExecuteAsync(null);
        string under = section.Difference;

        section.EstimateText = "1";
        await section.SaveEstimateCommand.ExecuteAsync(null);

        Assert.That((under, section.Difference, section.IsOver), Is.EqualTo(("Estimate 2h 30m: 1h left.", "Estimate 1h: 30m over.", true)));
        Assert.That((await _bed.CardTimes.ReadAsync(TimeBed.Card, CancellationToken.None)).EstimateHours, Is.EqualTo(1));
        Assert.That(_refresh.Reasons, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Section_RefusesAnEstimateThatIsNotANumberAndKeepsWhatWasTyped()
    {
        TimeSectionViewModel section = Section();
        await section.ShowAsync(TimeBed.Card);

        section.EstimateText = "about a day";
        await section.SaveEstimateCommand.ExecuteAsync(null);
        section.Apply(TimeBed.Card, await _bed.FiguresAsync(_card));

        Assert.That(section.Failure, Does.StartWith("'about a day' is not an estimate."));
        Assert.That(section.EstimateText, Is.EqualTo("about a day"), "a refresh does not take the owner's typing away");
    }

    [Test]
    public async Task Section_SetsTheTicketFromNowAndListsTheChange()
    {
        TimeSectionViewModel section = Section();
        await section.ShowAsync(TimeBed.Card);

        _bed.Clock.UtcNow = TimeLines.At(150);
        section.TicketText = "KEY-9";
        await section.SetTicketCommand.ExecuteAsync(null);
        string[] set = [.. section.TicketHistory.Cast<TimeTicketRow>().Select(row => row.Text)];
        string now = section.TicketNow;

        _bed.Clock.UtcNow = TimeLines.At(180);
        await section.FollowCardCommand.ExecuteAsync(null);

        Assert.That(now, Is.EqualTo("Time goes to KEY-9 (set by you)."));
        Assert.That(set, Is.EqualTo(new[]
        {
            "KEY-1 for everything until the next change (the card's first issue key)", "KEY-9 from 2026-03-10 11:30 (set by you)",
        }));
        Assert.That(section.TicketNow, Is.EqualTo("Time goes to KEY-1 (the card's first issue key)."));
        Assert.That(section.TicketHistory, Has.Count.EqualTo(3));
        Assert.That(section.TicketText, Is.Empty);
    }

    [Test]
    public async Task Panel_ShowsBothFiguresPerTicketPerDayForTheRange()
    {
        TimePanelViewModel panel = Panel(PackBinding.None.Instance, null);

        panel.Apply(await panel.GatherAsync(CancellationToken.None));

        Assert.That((panel.FromText, panel.ToText), Is.EqualTo(("2026-03-04", "2026-03-10")));
        Assert.That(panel.Rows.Cast<TimeDayRow>(), Is.EqualTo(new[]
        {
            new TimeDayRow("2026-03-10", "KEY-1", "1h 30m", "0s", "none", "1 session(s), 1 sub-agent(s) counted, 1 not counted"),
        }));
        Assert.That(panel.Summary, Is.EqualTo("Agent 1h 30m, attended 0s, over 1 ticket-day(s)."));
        Assert.That((panel.CanPost, panel.PostingNote), Is.EqualTo((false,
            "Posting is not configured: no pack is loaded. A pack offers it by declaring an action named time.post.")));
    }

    [Test]
    public async Task Panel_RefusesARangeThatIsNotTwoDaysInOrder()
    {
        TimePanelViewModel panel = Panel(PackBinding.None.Instance, null);

        panel.FromText = "2026-03-11";

        Assert.That(panel.Range, Is.Null);
        Assert.That(panel.Failure, Does.StartWith("'2026-03-11' to '2026-03-10' is not a range of days."));
        Assert.That(await panel.GatherAsync(CancellationToken.None), Is.Null);
        Assert.That(panel.ExportCommand.CanExecute(null), Is.False);
    }

    [Test]
    public async Task Panel_ExportsShowsThePathAndListsTheExport()
    {
        TimePanelViewModel panel = Panel(PackBinding.None.Instance, null);

        await panel.ExportCommand.ExecuteAsync(null);
        string first = panel.Status;
        TimeExportRow row = panel.Exports.Cast<TimeExportRow>().Single();

        await panel.ExportCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo($"Exported 1 entry, 1h 30m of agent time, to {row.Path}."));
            Assert.That(File.Exists(row.Path), Is.True);
            Assert.That(row.Heading, Is.EqualTo("2026-03-10 11:00: 2026-03-04 to 2026-03-10, 1 entry, 1h 30m of agent time"));
            Assert.That((row.State, row.CanPost), Is.EqualTo(("Not posted.", false)));
            Assert.That(panel.Status, Is.EqualTo("Nothing new to export: every day in this range was already exported at its current figure."));
            Assert.That(panel.Exports, Has.Count.EqualTo(1));
            Assert.That(panel.Failure, Is.Empty);
        });
    }

    [Test]
    public async Task Panel_OffersPostWhenThePackDeclaresTheActionAndShowsItsOutcome()
    {
        Runner runner = new() { Result = new PackActionResult.NotOk("The ticket is closed.", null) };
        TimePanelViewModel panel = Panel(Pack(), runner);

        await panel.ExportCommand.ExecuteAsync(null);
        TimeExportRow exported = panel.Exports.Cast<TimeExportRow>().Single();

        await panel.PostCommand.ExecuteAsync(exported.Id);
        (string Status, TimeExportRow Row) refused = (panel.Status, panel.Exports.Cast<TimeExportRow>().Single());

        runner.Result = new PackActionResult.Ok("Logged 1h 30m.", "https://tracker.example/worklog/7");
        await panel.PostCommand.ExecuteAsync(refused.Row.Id);
        TimeExportRow posted = panel.Exports.Cast<TimeExportRow>().Single();

        Assert.Multiple(() =>
        {
            Assert.That((panel.CanPost, panel.PostingNote), Is.EqualTo((true, "Post runs the action time.post of the pack synthetic.")));
            Assert.That(exported.CanPost, Is.True);
            Assert.That(refused.Status, Is.EqualTo("Not posted, the action said: The ticket is closed."));
            Assert.That((refused.Row.State, refused.Row.CanPost), Is.EqualTo(("Not posted, the action said: The ticket is closed.", true)));
            Assert.That(panel.Status, Is.EqualTo("Posted: Logged 1h 30m. https://tracker.example/worklog/7"));
            Assert.That(posted.State, Is.EqualTo("Posted 2026-03-10 11:00. Posted: Logged 1h 30m. https://tracker.example/worklog/7"));
            Assert.That(posted.CanPost, Is.False, "an export is posted once");
        });
    }

    private TimeSectionViewModel Section() => new(_bed.Service, _refresh, _ => "KEY-1");

    private TimePanelViewModel Panel(PackBinding pack, IPackActionRunner? runner) =>
        new(_bed.Service, _bed.Exporter, _bed.Ledger, new TimePoster(pack, runner ?? new Runner(), _bed.Ledger, _bed.Clock));

    private static PackBinding Pack() => new PackBinding.Loaded(new PackManifest("<packs>/synthetic", "synthetic", null, [],
        [new PackAction(TimePoster.ActionName, "<packs>/synthetic", "post-time", [], PackAction.DefaultTimeout)], [], [], []));

    private sealed class Requests : IRefreshRequests
    {
        public List<string> Reasons { get; } = [];

        public void Request(string reason) => Reasons.Add(reason);
    }

    private sealed class Runner : IPackActionRunner
    {
        public PackActionResult Result { get; set; } = new PackActionResult.CouldNotStart("not set");

        public Task<PackActionResult> RunAsync(PackAction action, string jsonPayload, CancellationToken cancellationToken) =>
            Task.FromResult(Result);
    }

    private sealed class Surface : IBoardSurface
    {
        public List<(string Card, CardFacet Facet)> Facets { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public List<string> Notices { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Facets.Add((cardKey, facet));

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Notices.Add(text);
    }
}
