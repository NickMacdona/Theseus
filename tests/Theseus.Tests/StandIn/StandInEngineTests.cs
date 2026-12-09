using System.Text.Json.Nodes;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Sessions;
using Theseus.Core.Stopping;
using Theseus.Launcher;
using Theseus.Tests.Pack;

namespace Theseus.Tests.StandIn;

/// <summary>
/// The stand-in driven end to end by the engine's own parts, unchanged: a launch composed with the
/// per-launch hooks file and the card in its environment, run by the launcher's runner, with
/// messages enqueued in the mailbox and handed over by the shipped hook executable.
/// </summary>
[TestFixture]
[NonParallelizable]
public class StandInEngineTests
{
    private const string SessionId = "7a7a7a7a-1111-4222-8333-444455556666";
    private const string ForkId = "8b8b8b8b-1111-4222-8333-444455556666";

    private const string StopText = "Write your handoff, then exit.";

    private const string HeldTool = """{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""";

    private const string NoTools = """{"steps":[{"type":"turn","tools":[]}]}""";

    private StandInBoard _board = null!;

    internal StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        _board = new StandInBoard();
    }

    [TearDown]
    public void TearDown() => _board?.Dispose();

    [Test]
    public async Task Launch_ThroughTheRunnerIsTrackedAndStoppedByTheShippedHook()
    {
        Session.WriteScenario(HeldTool);

        StandInLaunch launch = await _board.LaunchAsync(SessionId, "Begin the work.");
        int pid = await launch.Reporter.Started.Task;

        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        LiveSession live = await Session.WaitForStatusAsync(SessionId, "busy");
        Assert.That((live.Pid, live.Name, live.Entrypoint, live.Cwd), Is.EqualTo((pid, "engine-card", "cli", Session.WorkingDirectory)));

        DateTimeOffset now = DateTimeOffset.UtcNow;
        _board.Stops.Write(new PendingStopRequest(SessionId, StandInBoard.Card, "Sample card", StopText, now, now.AddMinutes(10)));
        SessionMessage stop = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Session.SendRelease(SessionId);

        JsonObject block = await Session.WaitForReceivedAsync(SessionId, "the stop text", line => (string?)line["kind"] == "stop-block");
        Assert.That((string?)block["text"], Is.EqualTo($"[board:{stop.Id}] {StopText}"));
        await Session.WaitForStatusAsync(SessionId, "idle");

        Assert.Multiple(() =>
        {
            Assert.That(_board.Stops.Delivered(SessionId)?.Text, Is.EqualTo(StopText));
            Assert.That(_board.Stops.Waiting(SessionId), Is.Null);
            Assert.That(_board.Receipt(stop)?.HookEvent, Is.EqualTo(HookEvents.Stop));
            Assert.That(StopMessage.DeliveredStop(_board.Mailbox.Delivered(StandInBoard.Card), SessionId)?.Message.Id, Is.EqualTo(stop.Id));
            Assert.That(Session.HookRuns(SessionId).Where(line => (string?)line["event"] == "Stop").Select(line => (bool)line["payload"]!["stop_hook_active"]!),
                Is.EqualTo(new[] { false, true }), "the turn a stop hook extended must not be handed anything again");
        });

        Session.SendExit(SessionId);
        ClaudeRunResult result = await launch.ResultAsync();

        Assert.That(result, Is.EqualTo(new ClaudeRunResult(SessionId, 0, false)));
        Assert.That(launch.Reporter.Reminted, Is.Empty);
        Assert.That(Session.ReadRegistry().Live, Is.Empty);
    }

    [Test]
    public async Task Launch_SetsTheCardTheLaunchAndTheDataFolderInTheSessionsEnvironment()
    {
        Session.WriteScenario(NoTools);

        StandInLaunch launch = await _board.LaunchAsync(SessionId, "Begin the work.");
        await TurnEndedAsync(SessionId);

        Dictionary<string, string?> received = Session.Received(SessionId)
            .Where(line => (string?)line["kind"] == "environment")
            .ToDictionary(line => (string)line["name"]!, line => (string?)line["value"]);

        Assert.Multiple(() =>
        {
            Assert.That(received["THESEUS_CARD"], Is.EqualTo(StandInBoard.Card));
            Assert.That(received["THESEUS_LAUNCH"], Is.EqualTo(launch.LaunchId));
            Assert.That(received["THESEUS_DATA"], Is.EqualTo(Session.DataDirectory));
            Assert.That(new SessionIndex(_board.Paths.SessionIndexDirectory).Find(SessionId)?.HooksRegistered, Is.True);
        });
    }

    [Test]
    public async Task Message_ReachesAWorkingSessionMidTurnAndIsConfirmedFromItsTranscript()
    {
        Session.WriteScenario(HeldTool);

        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        SessionMessage note = await _board.EnqueueAsync(StandInBoard.Note, "The build on the other card finished.");
        Session.SendRelease(SessionId);

        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the note as hook context", line => (string?)line["kind"] == "hook-context");
        await Session.WaitForStatusAsync(SessionId, "idle");
        DeliveryReceipt handed = _board.Receipt(note)!;

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)context["text"], Is.EqualTo($"[board:{note.Id}] The build on the other card finished."));
            Assert.That((handed.HookEvent, handed.SessionId, handed.SeenUtc), Is.EqualTo((HookEvents.PostToolUse, SessionId, (DateTimeOffset?)null)));
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });

        DeliveryReceipt seen = await _board.PumpUntilSeenAsync(SessionId, note);

        Assert.Multiple(() =>
        {
            Assert.That(seen.SeenUtc, Is.Not.Null);
            Assert.That(_board.Stops.Delivered(SessionId), Is.Null, "a delivered note is not a stop");
            Assert.That(SessionClosing.ShouldClose(_board.Stops.Delivered(SessionId), DateTimeOffset.UtcNow, "idle",
                DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow, alreadyAsked: false), Is.False,
                "nothing but a delivered stop may lead to /exit being typed");
            Assert.That(Session.Received(SessionId).Any(line => (string?)line["kind"] == "stop-block"), Is.False);
        });
    }

    [Test]
    public async Task Message_ForAnIdleSessionArrivesWithTheNextTypedPrompt()
    {
        Session.WriteScenario(NoTools);

        await _board.LaunchAsync(SessionId, "Begin the work.");
        await TurnEndedAsync(SessionId);

        SessionMessage note = await _board.EnqueueAsync(StandInBoard.Quiet, "Another card left you a note.", SessionId);
        Session.SendPrompt(SessionId, "Carry on.");

        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the note as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Does.StartWith($"[board:{note.Id}] "));
            Assert.That(_board.Receipt(note)?.HookEvent, Is.EqualTo(HookEvents.UserPromptSubmit));
        });

        Assert.That((await _board.PumpUntilSeenAsync(SessionId, note)).SeenUtc, Is.Not.Null);
    }

    [Test]
    public async Task Message_QueuedBeforeTheSessionStartsArrivesAsItStarts()
    {
        Session.WriteScenario(NoTools);
        SessionMessage note = await _board.EnqueueAsync(StandInBoard.Quiet, "Queued while nothing was running.");

        StandInLaunch launch = await _board.LaunchAsync(SessionId, "Begin the work.");

        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the note as hook context", line => (string?)line["kind"] == "hook-context");
        SessionSeen seen = new SessionsSeen(_board.Paths.SessionsSeenDirectory).Find(launch.LaunchId)!;

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.SessionStart));
            Assert.That((string?)context["text"], Does.StartWith($"[board:{note.Id}] "));
            Assert.That(_board.Receipt(note)?.HookEvent, Is.EqualTo(HookEvents.SessionStart));
            Assert.That((seen.SessionId, seen.Source, seen.CardKey, seen.LaunchId),
                Is.EqualTo((SessionId, "startup", StandInBoard.Card, launch.LaunchId)));
        });

        Assert.That((await _board.PumpUntilSeenAsync(SessionId, note)).SeenUtc, Is.Not.Null);
    }

    [Test]
    public async Task Message_IsNeverDeliveredOnASubAgentsHookEvents()
    {
        Session.WriteScenario("""
            {"steps":[{"type":"sub-agent","agentType":"Explore","description":"Find things",
              "tools":[{"name":"Glob","input":{"pattern":"**/*.cs"},"holdUntilRelease":true}]}]}
            """);

        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");

        SessionMessage note = await _board.EnqueueAsync(StandInBoard.Note, "For the session, not its sub-agent.");
        Session.SendRelease(SessionId);

        await Session.WaitForReceivedAsync(SessionId, "the note as hook context", line => (string?)line["kind"] == "hook-context");
        await Session.WaitForStatusAsync(SessionId, "idle");

        List<JsonObject> forSubAgent = [.. Session.HookRuns(SessionId).Where(line => line["payload"]?["agent_id"] is not null)];
        JsonObject delivering = Session.HookRuns(SessionId).Single(line => ((string?)line["stdout"] ?? string.Empty).Contains(note.Id));

        Assert.Multiple(() =>
        {
            Assert.That(forSubAgent.Select(line => (string?)line["event"]), Is.EqualTo(new[] { "PostToolUse" }),
                "the scenario must have run the hook for the sub-agent, or this proves nothing");
            Assert.That(forSubAgent.Select(line => ((string?)line["stdout"] ?? string.Empty, (string?)line["stderr"] ?? string.Empty, (int)line["exitCode"]!)),
                Is.All.EqualTo((string.Empty, string.Empty, 0)));
            Assert.That(delivering["payload"]!["agent_id"], Is.Null);
            Assert.That((string?)delivering["payload"]!["tool_name"], Is.EqualTo("Task"),
                "the session's own next hook event after the sub-agent finished carries the note");
            Assert.That(Session.Received(SessionId).Any(line => (string?)line["kind"] == "subagent-stop-block"), Is.False);
        });
    }

    [Test]
    public async Task Fork_StartsUnderTheMintedIdWithTheParentsHistoryAndIsSeenByTheBoard()
    {
        Session.WriteScenario(NoTools);

        await _board.LaunchAsync(SessionId, "Opening words of the parent.");
        await TurnEndedAsync(SessionId);

        StandInLaunch fork = await _board.LaunchAsync(ForkId, "Opening words of the fork.", forkFromSessionId: SessionId);
        await TurnEndedAsync(ForkId);

        JsonObject launched = Session.Received(ForkId).First(line => (string?)line["kind"] == "launch");
        SessionSeen seen = new SessionsSeen(_board.Paths.SessionsSeenDirectory).Find(fork.LaunchId)!;
        string forkTranscript = File.ReadAllText(Session.TranscriptPath(ForkId));

        Assert.Multiple(() =>
        {
            Assert.That(forkTranscript, Does.Contain("Opening words of the parent."), "a fork starts with its parent's conversation");
            Assert.That(forkTranscript, Does.Contain("Opening words of the fork."));
            Assert.That(File.ReadAllText(Session.TranscriptPath(SessionId)), Does.Not.Contain("Opening words of the fork."));
            Assert.That((bool?)launched["forkSession"], Is.True);
            Assert.That((seen.SessionId, seen.CardKey), Is.EqualTo((ForkId, StandInBoard.Card)));
            Assert.That(fork.Reporter.Reminted, Is.Empty);
            Assert.That(Session.ReadRegistry().Live.Select(live => live.SessionId), Is.EquivalentTo(new[] { SessionId, ForkId }));
        });

        Session.SendExit(ForkId);
        Session.SendExit(SessionId);

        Assert.That((await fork.ResultAsync()).ExitCode, Is.Zero);
    }

    [Test]
    public async Task Fork_OfASessionThatCannotBeResumedIsReportedAsFailedAndNeverReminted()
    {
        Session.WriteScenario(NoTools);

        StandInLaunch fork = _board.Start(_board.Compose(ForkId, "Opening words of the fork.", forkFromSessionId: SessionId));
        ClaudeRunResult result = await fork.ResultAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.ExitCode, Is.Not.Zero);
            Assert.That(result.SessionId, Is.EqualTo(ForkId));
            Assert.That(result.HoldTab, Is.True);
            Assert.That(result.Failure, Does.Contain(SessionId));
            Assert.That(fork.Reporter.Failures.Single(), Does.Contain("fork"));
            Assert.That(fork.Reporter.Reminted, Is.Empty, "a failed fork must never quietly become a fresh session");
            Assert.That(fork.Reporter.Starts, Is.EqualTo(1));
            Assert.That(File.Exists(Session.TranscriptPath(ForkId)), Is.False);
        });
    }

    [Test]
    public async Task Wrapper_FromTheSyntheticPackStartsTheSessionWithItsArgumentsEnvironmentAndExitCode()
    {
        const string prompt = "Say \"hello\" to the reviewer;\nthen stop.";

        PackBinding.Loaded pack = (PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("synthetic"));
        Session.WriteScenario("""{"steps":[{"type":"turn","tools":[]},{"type":"exit","code":7}]}""");

        StandInLaunch launch = _board.Start(_board.Compose(SessionId, prompt, LaunchMode.FirstRun, null, null,
            new PackLauncherContributor(pack.Manifest.Launcher!)));
        ClaudeRunResult result = await launch.Run.WaitAsync(TimeSpan.FromSeconds(60));

        IReadOnlyList<JsonObject> received = Session.Received(SessionId);

        Assert.Multiple(() =>
        {
            Assert.That(launch.Reporter.Failures, Is.Empty);
            Assert.That(launch.Spec.Wrapper!.Arguments[^1], Does.EndWith("Start-Session.ps1"));
            Assert.That(received.Where(line => (string?)line["kind"] == "prompt").Select(line => (string?)line["text"]),
                Is.EqualTo(new[] { prompt }), "quotes and a newline in the prompt must survive the wrapper");
            Assert.That(received.Any(line => (string?)line["kind"] == "environment"
                                             && (string?)line["name"] == "THESEUS_CARD"
                                             && (string?)line["value"] == StandInBoard.Card), Is.True);
            Assert.That(result.ExitCode, Is.EqualTo(7), "the wrapper's exit code is the session's");
            Assert.That(Directory.Exists(Path.Combine(Session.Root, "launch-args"))
                        && Directory.EnumerateFiles(Path.Combine(Session.Root, "launch-args")).Any(), Is.False,
                "the arguments file is removed once the wrapper has exited");
        });
    }

    [Test]
    public async Task Wrapper_ThatCannotBeStartedFailsTheLaunchAndStartsNothingDirectly()
    {
        Session.WriteScenario(NoTools);
        string missing = Path.Combine(Session.Root, "missing-wrapper.exe");

        StandInLaunch launch = _board.Start(_board.Compose(SessionId, "Begin the work.", LaunchMode.FirstRun, null, null,
            new FixedWrapper(new LaunchWrapper(missing, []))));
        ClaudeRunResult result = await launch.ResultAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.ExitCode, Is.EqualTo(ClaudeProcessRunner.CouldNotStart));
            Assert.That(result.HoldTab, Is.True);
            Assert.That(launch.Reporter.Failures.Single(), Does.Contain(missing));
            Assert.That(launch.Reporter.Starts, Is.Zero);
            Assert.That(File.Exists(Session.TranscriptPath(SessionId)), Is.False, "no session was started in the wrapper's place");
            Assert.That(Session.ReadRegistry().Live, Is.Empty);
        });
    }

    /// <summary>
    /// The registry says idle from the moment a session registers, before its first turn has run, so
    /// "the opening turn is over" is read from the Stop hook having run.
    /// </summary>
    private async Task TurnEndedAsync(string sessionId)
    {
        await Session.WaitForHookAsync(sessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop");
        await Session.WaitForStatusAsync(sessionId, "idle");
    }

    private sealed class FixedWrapper(LaunchWrapper wrapper) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft) => draft.Wrapper = wrapper;
    }
}
