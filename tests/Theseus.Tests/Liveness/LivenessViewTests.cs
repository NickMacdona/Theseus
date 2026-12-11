using System.Windows;
using System.Windows.Controls;
using Theseus.App.Features.Liveness;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Liveness;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Liveness;

/// <summary>The feature's templates, loaded on the shared STA host and laid out without being shown, and what the module and its participant put on the board.</summary>
[TestFixture]
[NonParallelizable]
public class LivenessViewTests
{
    private static readonly DateTimeOffset T0 = Lines.T0;

    [Test]
    public void LivenessResources_HasATemplateForEveryViewModelTheFeatureShows()
    {
        WpfHost.Run(() =>
        {
            LivenessResources dictionary = new();

            foreach (Type shown in new[] { typeof(LivenessLine), typeof(ActivityAgentRow), typeof(ActivitySectionViewModel) })
            {
                Assert.That(dictionary[new DataTemplateKey(shown)], Is.InstanceOf<DataTemplate>(), shown.Name);
            }
        });
    }

    [Test]
    public void Line_SaysWhatTheSessionIsDoingInAFewWords()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LivenessView.Line(Card(open: new ToolActivity("Bash", T0), openFor: TimeSpan.FromSeconds(250))).Text, Is.EqualTo("Bash for 4m"));
            Assert.That(LivenessView.Line(Card(since: TimeSpan.FromSeconds(130))).Text, Is.EqualTo("last activity 2m ago"));
            Assert.That(LivenessView.Line(Card(since: TimeSpan.FromSeconds(20))).Text, Is.EqualTo("last activity just now"));
            Assert.That(LivenessView.Line(Card(since: TimeSpan.FromMinutes(12), quiet: true)), Is.EqualTo(new LivenessLine("quiet for 12m", true)));
            Assert.That(LivenessView.Line(Card(since: TimeSpan.FromMinutes(75), dead: true)),
                Is.EqualTo(new LivenessLine("nothing for 1h 15m, probably dead", true)));
            Assert.That(LivenessView.Line(Card(agents: [Agent(SubAgentState.Running), Agent(SubAgentState.Running), Agent(SubAgentState.Finished)])).Text,
                Is.EqualTo("last activity just now, 2 sub-agents"));
            Assert.That(LivenessView.Line(Card(agents: [Agent(SubAgentState.Running), Agent(SubAgentState.Quiet), Agent(SubAgentState.ProbablyDead)])),
                Is.EqualTo(new LivenessLine("last activity just now, 2 sub-agents (1 quiet), 1 probably dead", true)));
        });
    }

    [Test]
    public void Line_SaysASessionKeptAliveByItsSubAgentsIsWaitingOnThem()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LivenessView.Line(Card(since: TimeSpan.FromSeconds(130), open: new ToolActivity("Task", T0), openFor: TimeSpan.FromMinutes(90),
                    agents: [Agent(SubAgentState.Running)], waiting: true)),
                Is.EqualTo(new LivenessLine("waiting on 1 sub-agent, last wrote 2m ago", false)));
            Assert.That(LivenessView.Line(Card(since: TimeSpan.FromSeconds(130),
                    agents: [Agent(SubAgentState.Running), Agent(SubAgentState.Quiet), Agent(SubAgentState.ProbablyDead)], waiting: true)),
                Is.EqualTo(new LivenessLine("waiting on 2 sub-agents (1 quiet), last wrote 2m ago, 1 probably dead", true)));
            Assert.That(LivenessView.Detail(Card(since: TimeSpan.FromSeconds(130), agents: [Agent(SubAgentState.Running)], waiting: true)).Summary,
                Is.EqualTo("Working, waiting on 1 sub-agent; last activity 2m ago."));
        });
    }

    [Test]
    public void Line_IsEqualWithinTheSameMinuteSoTheCardIsNotRedrawn()
    {
        LivenessLine early = LivenessView.Line(Card(open: new ToolActivity("Bash", T0), openFor: TimeSpan.FromSeconds(241)));
        LivenessLine late = LivenessView.Line(Card(open: new ToolActivity("Bash", T0), openFor: TimeSpan.FromSeconds(299)));

        Assert.That(late, Is.EqualTo(early).And.Not.SameAs(early));
    }

    [Test]
    public void Line_DrawsAQuietCardUnlikeAnActiveOne()
    {
        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();

            TextBlock active = WpfHost.Descendants<TextBlock>(Draw(new LivenessLine("Bash for 4m", false))).Single();
            TextBlock quiet = WpfHost.Descendants<TextBlock>(Draw(new LivenessLine("quiet for 12m", true))).Single();

            Assert.Multiple(() =>
            {
                Assert.That((active.Text, quiet.Text), Is.EqualTo(("Bash for 4m", "quiet for 12m")));
                Assert.That(quiet.Foreground.ToString(), Is.Not.EqualTo(active.Foreground.ToString()));
                Assert.That(quiet.FontWeight, Is.Not.EqualTo(active.FontWeight));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public async Task DrawerSection_ShowsTheSessionAndARowPerSubAgentOfTheCardOnShow()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one").WithCard("card-two", "Card two"));
        CardLiveness card = Card(open: new ToolActivity("Task", T0), openFor: TimeSpan.FromMinutes(6), since: TimeSpan.FromMinutes(1),
            agents:
            [
                Agent(SubAgentState.Running, open: new ToolActivity("Glob", T0)),
                Agent(SubAgentState.ProbablyDead, since: TimeSpan.FromHours(2)),
                Agent(SubAgentState.Finished, last: new ToolActivity("Write", T0)),
            ]);

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            fixture.Shell.Refresh();
            ActivitySectionViewModel section = new(fixture.Shell.Drawer);
            section.Show(new Dictionary<string, ActivityDetail> { ["card-one"] = LivenessView.Detail(card) });

            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-two"));
            List<string> other = [.. WpfHost.VisibleText(Draw(section, 420, 400))];
            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one"));
            List<string> shown = [.. WpfHost.VisibleText(Draw(section, 420, 400))];

            Assert.Multiple(() =>
            {
                Assert.That(other, Is.EqualTo(new[] { "This card has no live session." }));
                Assert.That(shown, Is.EqualTo(new[]
                {
                    "Working; last activity 1m ago.",
                    "Open tool call: Task, running for 6m.",
                    "Sub-agents",
                    "running", "Explore \"Find things\"", "Last activity just now; Glob running for <1m.",
                    "PROBABLY DEAD", "Explore \"Find things\"", "Last activity 2h ago; no tool call yet.",
                    "finished", "Explore \"Find things\"", "Last activity just now; last tool Write.",
                }));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public async Task Register_OffersTheSleepLogAndAddsTheParticipantSectionAndTemplatesStartingNothing()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        FakePowerFactory power = new();

        WpfHost.Run(() => fixture.Registry.Run([new LivenessModule(power.Create)]));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Service<ISleepLog>(), Is.InstanceOf<SleepLog>());
            Assert.That(((SleepLog)fixture.Registry.Service<ISleepLog>()).Path,
                Is.EqualTo(Path.Combine(fixture.Paths.DataDirectory, "power", "sleep.jsonl")));
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => (participant.Name, participant.MinimumInterval)),
                Is.EqualTo(new[] { ("liveness", TimeSpan.FromSeconds(15)) }));
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>().Single().Title, Is.EqualTo("Activity"));
            Assert.That(fixture.Registry.Contributions<ResourceDictionary>().Single(), Is.InstanceOf<LivenessResources>());
            Assert.That(power.Created, Is.Zero, "composing the board starts no watch");
        });
    }

    [Test]
    public async Task Register_WithAnInvalidSettingsFileFailsNamingTheProperty()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        Directory.CreateDirectory(fixture.Paths.FeaturesDirectory);
        File.WriteAllText(Path.Combine(fixture.Paths.FeaturesDirectory, "liveness.json"), """{ "quietDuringToolCall": "00:00:00" }""");

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => WpfHost.Run(() => fixture.Registry.Run([new LivenessModule(new FakePowerFactory().Create)])))!;

        Assert.That(thrown.Message, Does.Contain("QuietDuringToolCall"));
    }

    [Test]
    public async Task GatherAsync_SetsALineOnEachCardWithALiveSessionClearsTheOthersAndNoticesOnce()
    {
        string folder = Lines.TempFolder("participant");

        try
        {
            await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
            ManualClock clock = new(T0);
            FakePowerFactory power = new();
            SleepLog sleep = new(Path.Combine(folder, SleepLog.FileName));
            SleepWatch watch = new(sleep, clock, Lines.Settings with { GapTickInterval = TimeSpan.FromHours(1) }, TimeZoneInfo.Utc);
            using SleepWatchHost host = new(watch, power.Create, TimeSpan.FromHours(1));
            ActivityTracker tracker = new(() => clock.UtcNow, Lines.Settings);
            LivenessBoard board = new(tracker, sleep, new CardDataStore(Path.Combine(folder, "cards")), new CardLog(Path.Combine(folder, "cards")),
                clock, Lines.Settings);
            ActivitySectionViewModel section = WpfHost.Run(() => new ActivitySectionViewModel(fixture.Shell.Drawer));
            LivenessParticipant participant = new(watch, host.Start, board, section);

            tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash")]);
            BoardSnapshot snapshot = new(
            [
                Workstream("card-live", Lines.SessionId),
                Workstream("card-ended", "99999999-2222-4333-8444-555555555555"),
                Workstream("card-new", null),
            ],
            [new LiveSession(4242, Lines.SessionId, null, null, "busy", "cli", T0)],
            T0);

            clock.UtcNow = T0.AddMinutes(4);
            RecordingSurface first = new();
            (await participant.GatherAsync(snapshot, CancellationToken.None))(first);
            clock.UtcNow = T0.AddMinutes(31);
            RecordingSurface quiet = new();
            (await participant.GatherAsync(snapshot, CancellationToken.None))(quiet);
            RecordingSurface again = new();
            (await participant.GatherAsync(snapshot, CancellationToken.None))(again);

            Assert.Multiple(() =>
            {
                Assert.That(power.Created, Is.EqualTo(1), "the first refresh starts the watch, once");
                Assert.That(first.Facets[("card-live", LivenessParticipant.Slot)],
                    Is.EqualTo(CardFacet.Line(LivenessParticipant.Slot, LivenessParticipant.LineOrder, new LivenessLine("Bash for 4m", false))));
                Assert.That(first.Cleared, Is.EquivalentTo(new[] { ("card-ended", LivenessParticipant.Slot), ("card-new", LivenessParticipant.Slot) }));
                Assert.That(quiet.Facets[("card-live", LivenessParticipant.Slot)].ViewModel, Is.EqualTo(new LivenessLine("quiet for 31m", true)));
                Assert.That(quiet.Notices, Is.EqualTo(new[] { "Card card-live: quiet for 31m while working; Bash has been running for 31m." }));
                Assert.That(again.Notices, Is.Empty);
                Assert.That(again.Facets, Is.EqualTo(quiet.Facets), "an unchanged card gets an equal line");
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static Workstream Workstream(string key, string? sessionId) =>
        new(key, $"Card {key}", "#208DD7", false, @"<root>\sample-repo", [], "Carry on.", 0, "Doing", false, false, false, sessionId, [], null, T0);

    private static CardLiveness Card(
        TimeSpan? since = null, bool quiet = false, ToolActivity? open = null, TimeSpan? openFor = null, IReadOnlyList<SubAgentLiveness>? agents = null,
        bool dead = false, bool waiting = false) =>
        new("card-one", true, quiet || dead, dead, since ?? TimeSpan.Zero, null, open, openFor, agents ?? [], waiting);

    private static SubAgentLiveness Agent(SubAgentState state, TimeSpan? since = null, ToolActivity? open = null, ToolActivity? last = null) =>
        new(Guid.NewGuid().ToString("N")[..17], "Explore", "Find things", state, since ?? TimeSpan.Zero, last ?? open, open,
            open is null ? null : TimeSpan.FromSeconds(10));

    private static IDisposable Templates()
    {
        LivenessResources dictionary = new();

        Application.Current.Resources.MergedDictionaries.Add(dictionary);

        return new Removal(dictionary);
    }

    private static FrameworkElement Draw(object viewModel, double width = 400, double height = 60)
    {
        ContentControl host = new() { Content = viewModel };

        WpfHost.Layout(host, width, height);

        return host;
    }

    private sealed class FakePowerFactory
    {
        public int Created { get; private set; }

        public IPowerNotifications Create()
        {
            Created++;

            return new FakePower();
        }
    }

    private sealed class Removal(ResourceDictionary dictionary) : IDisposable
    {
        public void Dispose() => Application.Current.Resources.MergedDictionaries.Remove(dictionary);
    }

    private sealed class RecordingSurface : IBoardSurface
    {
        public Dictionary<(string Card, string Slot), CardFacet> Facets { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public List<string> Notices { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Notices.Add(text);
    }
}
