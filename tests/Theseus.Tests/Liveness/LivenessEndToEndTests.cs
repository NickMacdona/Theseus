using Theseus.App.Features.Delivery;
using Theseus.App.Features.Liveness;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Liveness;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;
using Theseus.Tests.Features;
using Theseus.Tests.StandIn;
using Theseus.Tests.Views;

namespace Theseus.Tests.Liveness;

/// <summary>
/// A live stand-in session followed by the real transcript follower and pump, judged with tiny
/// thresholds read from a settings file in the test's data folder. Sessions start with no window.
/// </summary>
[TestFixture]
[NonParallelizable]
[CancelAfter(180_000)]
public class LivenessEndToEndTests
{
    private const string SessionId = "7a7a7a7a-1111-4222-8333-444455556666";

    private const string HeldTool = """{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""";

    private const string HeldSubAgent =
        """{"steps":[{"type":"sub-agent","agentType":"Explore","description":"Find things","tools":[{"name":"Glob","input":{"pattern":"**/*.cs"},"holdUntilRelease":true}]}]}""";

    private const string TinyThresholds = """
        {
          "quietBetweenToolCalls": "00:00:01",
          "quietDuringToolCall": "00:00:02",
          "goneAfter": "00:10:00",
          "gapTickInterval": "00:01:00",
          "gapTolerance": "00:01:00"
        }
        """;

    private StandInBoard _board = null!;
    private ShellFixture _shell = null!;
    private ActivityTracker _tracker = null!;
    private TranscriptPumpParticipant _pump = null!;
    private LivenessParticipant _participant = null!;
    private SleepWatchHost _host = null!;
    private CardLog _log = null!;
    private List<string> _notices = null!;
    private CardFacet? _line;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();
        _shell = WpfHost.Run(() => new ShellFixture());
        _notices = [];
        _line = null;
    }

    private void Compose(string? settingsJson)
    {
        if (settingsJson is not null)
        {
            Directory.CreateDirectory(_board.Paths.FeaturesDirectory);
            File.WriteAllText(Path.Combine(_board.Paths.FeaturesDirectory, "liveness.json"), settingsJson);
        }

        FeatureSettings store = new(_board.Paths.FeaturesDirectory);
        LivenessSettings settings = store.Read<LivenessSettings>(LivenessSettings.Feature).Validated(store.PathFor(LivenessSettings.Feature));
        ISystemClock clock = new SystemClock();
        SleepLog sleep = new(SleepLog.PathIn(_board.Paths));
        TranscriptFollower follower = new(_board.Paths, Path.Combine(_board.Paths.DataDirectory, "liveness-offsets.json"));
        SleepWatch watch = new(sleep, clock, settings, TimeZoneInfo.Local);

        _log = new CardLog(_board.Paths.CardsRoot);
        _tracker = new ActivityTracker(() => clock.UtcNow, settings);
        follower.Subscribe(_tracker);
        _pump = new TranscriptPumpParticipant(follower);
        _host = new SleepWatchHost(watch, () => new FakePower(), settings.GapTickInterval);
        _participant = new LivenessParticipant(watch, _host.Start,
            new LivenessBoard(_tracker, sleep, new CardDataStore(_board.Paths.CardsRoot), _log, clock, settings),
            WpfHost.Run(() => new ActivitySectionViewModel(_shell.Shell.Drawer)));
    }

    [TearDown]
    public async Task TearDown()
    {
        _host?.Dispose();
        _board?.Dispose();

        if (_shell is not null)
        {
            await _shell.DisposeAsync();
        }
    }

    [Test]
    public async Task HeldToolCall_GoesQuietOnceWithANoticeAndALogEntryAndReleasingItClearsIt()
    {
        Compose(TinyThresholds);
        Session.WriteScenario(HeldTool);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        await Session.WaitForAsync("the board to see the open Bash call", () =>
            Refresh() && _tracker.Snapshot(SessionId, TimeSpan.FromHours(1))?.Facts.OpenTool?.Name == "Bash" ? "open" : null);
        LivenessLine quiet = await Session.WaitForAsync("the session to be shown as quiet", () =>
            Refresh() && Line() is { NeedsAttention: true } line ? line : null);

        Refresh();
        Refresh();
        List<CardLogEntry> entries = await LogAsync();

        Assert.Multiple(() =>
        {
            Assert.That(quiet.Text, Does.StartWith("quiet for "));
            Assert.That(_notices, Has.Count.EqualTo(1));
            Assert.That(_notices[0], Does.StartWith("Sample card: quiet for ").And.Contain("while working; Bash has been running for"));
            Assert.That(entries.Select(entry => (entry.Kind, entry.Text, entry.Reference)),
                Is.EqualTo(new[] { ("liveness", _notices[0], (string?)SessionId) }));
        });

        Session.SendRelease(SessionId);
        await Session.WaitForHookAsync(SessionId, "the end of the turn", line => (string?)line["event"] == "Stop");
        LivenessLine cleared = await Session.WaitForAsync("the quiet line to clear", () =>
            Refresh() && Line() is { NeedsAttention: false } line ? line : null);

        Assert.That(cleared.Text, Does.StartWith("last activity"));
        Assert.That(_notices, Has.Count.EqualTo(1), "clearing is silent");
    }

    [Test]
    public async Task SubAgent_IsShownRunningThenFinished()
    {
        Compose(null);
        Session.WriteScenario(HeldSubAgent);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");

        LivenessLine running = await Session.WaitForAsync("the sub-agent to be counted as running", () =>
            Refresh() && Line() is { } line && line.Text.Contains("1 sub-agent", StringComparison.Ordinal) ? line : null);
        SubAgentActivity during = _tracker.Snapshot(SessionId, TimeSpan.FromHours(1))!.SubAgents.Single();

        Session.SendRelease(SessionId);
        await Session.WaitForHookAsync(SessionId, "the end of the turn", line => (string?)line["event"] == "Stop");
        SubAgentActivity finished = await Session.WaitForAsync("the sub-agent to be seen finished", () =>
            Refresh() && _tracker.Snapshot(SessionId, TimeSpan.FromHours(1))?.SubAgents.SingleOrDefault() is { Finished: true } agent ? agent : null);
        Refresh();

        Assert.Multiple(() =>
        {
            Assert.That((during.AgentType, during.Description, during.Finished), Is.EqualTo(("Explore", "Find things", false)));
            Assert.That(during.Facts.OpenTool?.Name, Is.EqualTo("Glob"));
            Assert.That(running, Is.EqualTo(new LivenessLine("waiting on 1 sub-agent, last wrote just now", false)));
            Assert.That(finished.AgentId, Is.EqualTo(during.AgentId));
            Assert.That(Line()?.Text, Does.Not.Contain("sub-agent"), "a finished sub-agent is not counted as running");
        });
    }

    /// <summary>One refresh: the pump reads the transcripts, then the participant judges them. Always true, for use in a probe.</summary>
    private bool Refresh()
    {
        Workstream card = new(StandInBoard.Card, "Sample card", "#208DD7", false, Session.WorkingDirectory, [], "Carry on.", 0,
            "Doing", false, false, false, SessionId, [], null, DateTimeOffset.UtcNow);
        BoardSnapshot snapshot = new([card], Session.ReadRegistry().Live, DateTimeOffset.UtcNow);
        Surface surface = new(this);

        _pump.GatherAsync(snapshot, CancellationToken.None).GetAwaiter().GetResult()(surface);
        _participant.GatherAsync(snapshot, CancellationToken.None).GetAwaiter().GetResult()(surface);

        return true;
    }

    private LivenessLine? Line() => _line?.ViewModel as LivenessLine;

    private async Task<List<CardLogEntry>> LogAsync()
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(StandInBoard.Card, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }

    private sealed class Surface(LivenessEndToEndTests test) : IBoardSurface
    {
        public void SetFacet(string cardKey, CardFacet facet) => test._line = facet;

        public void ClearFacet(string cardKey, string slot) => test._line = null;

        public void Notice(string text)
        {
            Assert.That(text, Does.Not.StartWith("Some transcript lines were not processed"), "a transcript observer failed");
            test._notices.Add(text);
        }
    }
}
