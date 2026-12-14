using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Features.Notes;
using Theseus.App.Services;
using Theseus.Core.Attention;
using Theseus.Core.Domain;
using Theseus.Core.Mcp;
using Theseus.Core.Persistence;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;
using Theseus.Core.Transcripts;
using Theseus.Launcher;
using Theseus.Tests.Transcripts;

namespace Theseus.Tests.StandIn;

/// <summary>The stand-in session itself: what it writes, what it runs, and what it refuses.</summary>
[TestFixture]
public class StandInTests
{
    private const string SessionId = "5e5e5e5e-1111-4222-8333-444455556666";

    private const string ForkId = "6f6f6f6f-1111-4222-8333-444455556666";

    private StandInSession _session = null!;

    [SetUp]
    public void SetUp() => _session = StandInSession.Create();

    [TearDown]
    public void TearDown() => _session.Dispose();

    [Test]
    public async Task Version_PrintsTheStandInVersionSoItIsNeverTakenForTheRealOne()
    {
        int exitCode = await _session.RunAsync("--version");

        Assert.That(exitCode, Is.Zero);
        Assert.That(_session.StandardOutput.Trim(), Is.EqualTo("0.0.0-standin (Theseus stand-in)"));
    }

    [Test]
    public async Task Start_WithoutTheClaudeHomeVariable_ExitsNonZeroNamingIt()
    {
        _session.Start(["--session-id", SessionId, "hello"], withHome: false);

        int exitCode = await _session.WaitForExitAsync();

        Assert.That(exitCode, Is.Not.Zero);
        Assert.That(_session.StandardError, Does.Contain("THESEUS_CLAUDE_HOME"));
        Assert.That(Directory.EnumerateFileSystemEntries(_session.ClaudeHome), Is.Empty);
    }

    [Test]
    public async Task Start_WithAnUnknownFlag_FailsOnStandardError()
    {
        int exitCode = await _session.RunAsync("--session-id", SessionId, "--no-such-flag", "hello");

        Assert.That(exitCode, Is.Not.Zero);
        Assert.That(_session.StandardError, Does.Contain("unknown option '--no-such-flag'"));
    }

    [Test]
    public async Task Registry_PassesTheRealReadersLivenessCheckWithTheLaunchFacts()
    {
        _session.Start("--session-id", SessionId, "-n", "sample-card", "hello");

        LiveSession live = await _session.WaitForStatusAsync(SessionId, "idle");

        Assert.That(live.Pid, Is.EqualTo(_session.ProcessId));
        Assert.That(live.Cwd, Is.EqualTo(_session.WorkingDirectory));
        Assert.That(live.Name, Is.EqualTo("sample-card"));
        Assert.That(live.Entrypoint, Is.EqualTo("cli"));
        Assert.That(live.IsAdoptable, Is.True);
        Assert.That(live.LastSeenUtc, Is.Not.Null);
        Assert.That(live.StatusSinceUtc, Is.Not.Null);
    }

    [Test]
    public async Task Status_MovesFromBusyDuringATurnToIdleAfterIt()
    {
        _session.WriteScenario("""{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""");
        _session.Start("--session-id", SessionId, "hello");

        await _session.WaitForStatusAsync(SessionId, "busy");
        _session.SendRelease(SessionId);
        LiveSession idle = await _session.WaitForStatusAsync(SessionId, "idle");

        Assert.That(idle.SessionId, Is.EqualTo(SessionId));
    }

    [Test]
    public async Task WaitUser_SetsTheStatusToWaitingUntilInputArrives()
    {
        _session.WriteScenario("""{"steps":[{"type":"wait-user"},{"type":"turn","tools":[]}]}""");
        _session.Start("--session-id", SessionId);

        await _session.WaitForStatusAsync(SessionId, "waiting");
        _session.SendPrompt(SessionId, "carry on");

        await _session.WaitForReceivedAsync(SessionId, "the typed prompt", line => Kind(line) == "prompt");
        await _session.WaitForStatusAsync(SessionId, "idle");
    }

    [Test]
    public async Task Transcript_IsReadByTheRealFollowerWithEveryShapeItWrites()
    {
        _session.WriteScenario("""
            {"steps":[
              {"type":"turn","tools":[
                {"name":"Read","input":{"file_path":"C:\\work\\sample\\widget.cs"}},
                {"name":"Bash","input":{"command":"dotnet build"},"result":"Build failed","isError":true}]},
              {"type":"compact","trigger":"auto"},
              {"type":"sub-agent","agentType":"Explore","description":"Find the widget tests","writesFiles":true,
               "tools":[{"name":"Glob","input":{"pattern":"**/*.cs"}}]},
              {"type":"exit"}
            ]}
            """);
        _session.SendPrompt(SessionId, "Now find the tests.");

        int exitCode = await _session.RunAsync("--session-id", SessionId, "Rename the widget.");
        Assert.That(exitCode, Is.Zero, _session.Diagnostics());

        RecordingObserver observer = await Follow(SessionId);
        List<TranscriptLine> main = [.. observer.Batches.Where(batch => !batch.Source.IsSubAgent).SelectMany(batch => batch.Lines)];
        List<TranscriptLine> agent = [.. observer.Batches.Where(batch => batch.Source.IsSubAgent).SelectMany(batch => batch.Lines)];
        List<ToolCall> calls = [.. main.SelectMany(line => line.ToolCalls)];

        Assert.That(main, Has.All.Matches<TranscriptLine>(line => line.SessionId == SessionId));
        Assert.That(calls.Select(call => call.Name), Is.EqualTo(new[] { "Read", "Bash", "Task" }));
        Assert.That(calls[0].FilePath, Is.EqualTo("C:\\work\\sample\\widget.cs"));
        Assert.That(calls[1].Command, Is.EqualTo("dotnet build"));
        Assert.That(main.SelectMany(line => line.ToolResults).Select(result => (result.ToolUseId, result.IsError)),
            Is.EqualTo(calls.Select(call => (call.Id, call.Name == "Bash"))));
        Assert.That(main.Count(line => line.TurnDurationMs is not null), Is.EqualTo(2));
        Assert.That(main.Single(line => line.IsCompactBoundary).Compaction, Is.EqualTo(new CompactionMetadata("auto", 150_000, 9_000)));
        Assert.That(main.Count(line => line.IsCompactSummary), Is.EqualTo(1));

        Assert.That(agent, Is.Not.Empty);
        Assert.That(agent, Has.All.Matches<TranscriptLine>(line => line.IsSidechain && line.SessionId == SessionId && line.AgentId is { Length: 17 }));
        Assert.That(agent.SelectMany(line => line.ToolCalls).Select(call => call.Name), Is.EqualTo(new[] { "Glob", "Write" }));
        SubAgentMeta meta = observer.Metas.Last().Meta;
        Assert.That(meta, Is.EqualTo(new SubAgentMeta(agent[0].AgentId!, "Explore", "Find the widget tests", calls[2].Id, Finished: true)));
    }

    [Test]
    public async Task ProjectFolder_IsTheWorkingDirectoryWithEveryNonAlphanumericCharacterAsADash()
    {
        await _session.RunAsync("-p", "--session-id", SessionId, "hello");

        string folder = Path.GetFileName(Path.GetDirectoryName(Directory.EnumerateFiles(Path.Combine(_session.ClaudeHome, "projects"), "*.jsonl", SearchOption.AllDirectories).Single()))!;

        Assert.That(folder, Is.EqualTo(StandInSession.ProjectFolderName(_session.WorkingDirectory)));
        Assert.That(folder, Does.Match("^[A-Za-z0-9-]+$"));
    }

    [Test]
    public async Task Resume_AppendsToTheSameTranscript()
    {
        await _session.RunAsync("-p", "--session-id", SessionId, "first");
        List<string?> before = [.. _session.TranscriptLines(SessionId).Select(line => (string?)line["uuid"])];

        int exitCode = await _session.RunAsync("-p", "--resume", SessionId, "second");

        IReadOnlyList<JsonObject> after = _session.TranscriptLines(SessionId);
        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        Assert.That(after.Take(before.Count).Select(line => (string?)line["uuid"]), Is.EqualTo(before));
        Assert.That(after.Where(IsPrompt).Select(line => (string?)line["message"]!["content"]), Is.EqualTo(new[] { "first", "second" }));
        Assert.That((string?)after[before.Count]["parentUuid"], Is.EqualTo(before[^1]));
        Assert.That(Directory.EnumerateFiles(_session.ProjectDirectory, "*.jsonl"), Has.Exactly(1).Items);
    }

    [Test]
    public async Task ForkWithAChosenSessionId_StartsTheNewTranscriptWithACopyOfTheParentsHistory()
    {
        await _session.RunAsync("-p", "--session-id", SessionId, "first");
        IReadOnlyList<JsonObject> parent = _session.TranscriptLines(SessionId);

        int exitCode = await _session.RunAsync("-p", "--resume", SessionId, "--fork-session", "--session-id", ForkId, "forked");

        IReadOnlyList<JsonObject> child = _session.TranscriptLines(ForkId);
        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        Assert.That(child.Take(parent.Count).Select(line => (string?)line["uuid"]), Is.EqualTo(parent.Select(line => (string?)line["uuid"])));
        Assert.That(child.Select(line => (string?)line["sessionId"]), Has.All.EqualTo(ForkId));
        Assert.That(child.Where(IsPrompt).Select(line => (string?)line["message"]!["content"]), Is.EqualTo(new[] { "first", "forked" }));
        Assert.That(_session.TranscriptLines(SessionId), Has.Count.EqualTo(parent.Count));
    }

    [Test]
    public async Task ResumeOfAnUnknownSession_FailsInsideTheRunnersRemintWindow()
    {
        Stopwatch clock = Stopwatch.StartNew();

        int exitCode = await _session.RunAsync("--resume", SessionId, "hello");

        Assert.That(exitCode, Is.Not.Zero);
        Assert.That(clock.Elapsed, Is.LessThan(ClaudeProcessRunner.RemintWindow));
        Assert.That(_session.StandardError, Does.Contain("No conversation found"));
        Assert.That(Directory.Exists(_session.SessionsDirectory), Is.False);
    }

    [Test]
    public async Task Hooks_EachEventFiresWithTheDocumentedPayloadKeysAndTheSessionsEnvironment()
    {
        TestHook hook = new(_session.Root);
        _session.Environment[TestHook.MarkerVariable] = "marker-7";
        _session.WriteScenario("""{"steps":[{"type":"sub-agent","agentType":"Explore","description":"Look around"}]}""");

        int exitCode = await _session.RunAsync("-p", "--session-id", SessionId, "--settings",
            hook.Settings("SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Stop", "SubagentStop"), "hello");

        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        Dictionary<string, JsonObject> first = [];
        foreach ((string marker, JsonObject payload) in hook.Runs())
        {
            Assert.That(marker, Is.EqualTo("marker-7"));
            first.TryAdd((string)payload["hook_event_name"]!, payload);
        }

        string[] common = ["cwd", "hook_event_name", "session_id", "transcript_path"];
        AssertKeys(first["SessionStart"], [.. common, "source"]);
        AssertKeys(first["UserPromptSubmit"], [.. common, "permission_mode", "prompt", "prompt_id"]);
        AssertKeys(first["PreToolUse"], [.. common, "effort", "permission_mode", "prompt_id", "tool_input", "tool_name", "tool_use_id"]);
        AssertKeys(first["PostToolUse"], [.. common, "duration_ms", "effort", "permission_mode", "prompt_id", "tool_input", "tool_name", "tool_response", "tool_use_id"]);
        string[] stop = [.. common, "background_tasks", "effort", "last_assistant_message", "permission_mode", "prompt_id", "session_crons", "stop_hook_active"];
        AssertKeys(first["Stop"], stop);
        AssertKeys(first["SubagentStop"], [.. stop, "agent_id", "agent_transcript_path", "agent_type"]);
        Assert.That((string?)first["SessionStart"]["source"], Is.EqualTo("startup"));
        Assert.That((string?)first["SessionStart"]["transcript_path"], Is.EqualTo(_session.TranscriptPath(SessionId)));
        Assert.That((bool)first["Stop"]["stop_hook_active"]!, Is.False);
        Assert.That((string?)first["SubagentStop"]["agent_id"], Has.Length.EqualTo(17));
    }

    [Test]
    public async Task SessionStart_OnAResume_SaysResume()
    {
        await _session.RunAsync("-p", "--session-id", SessionId, "first");
        TestHook hook = new(_session.Root);

        await _session.RunAsync("-p", "--resume", SessionId, "--settings", hook.Settings("SessionStart"), "second");

        Assert.That(hook.Runs().Select(run => (string?)run.Payload["source"]), Is.EqualTo(new[] { "resume" }));
    }

    [Test]
    public async Task AdditionalContext_IsRecordedAsReceivedAndWrittenToTheTranscript()
    {
        TestHook hook = new(_session.Root);
        hook.ReplyOnce("UserPromptSubmit", stdout: """{"hookSpecificOutput":{"hookEventName":"UserPromptSubmit","additionalContext":"[board:token-41] a fact"}}""");

        int exitCode = await _session.RunAsync("-p", "--session-id", SessionId, "--settings", hook.Settings("UserPromptSubmit"), "hello");

        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        JsonObject context = _session.Received(SessionId).Single(line => Kind(line) == "hook-context");
        Assert.That((string?)context["event"], Is.EqualTo("UserPromptSubmit"));
        Assert.That((string?)context["text"], Is.EqualTo("[board:token-41] a fact"));
        RecordingObserver observer = await Follow(SessionId);
        Assert.That(observer.Lines.Where(line => line.Text.Contains("[board:token-41]")).Select(line => line.Type), Is.EqualTo(new[] { "attachment" }));
    }

    [Test]
    public async Task StopHookExitingTwo_KeepsTheSessionGoingOnceWithStopHookActive()
    {
        TestHook hook = new(_session.Root);
        hook.ReplyOnce("Stop", stderr: "Write the handoff, then exit.", exitCode: 2);
        _session.WriteScenario("""{"steps":[{"type":"turn","tools":[],"afterStopBlock":[{"name":"Write","input":{"file_path":"C:\\work\\handoff.md"}}]}]}""");

        int exitCode = await _session.RunAsync("-p", "--session-id", SessionId, "--settings", hook.Settings("Stop"), "hello");

        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        Assert.That(_session.Received(SessionId).Where(line => Kind(line) == "stop-block").Select(line => (string?)line["text"]),
            Is.EqualTo(new[] { "Write the handoff, then exit." }));
        Assert.That(hook.Runs().Select(run => (bool)run.Payload["stop_hook_active"]!), Is.EqualTo(new[] { false, true }));
        RecordingObserver observer = await Follow(SessionId);
        Assert.That(observer.Lines.SelectMany(line => line.ToolCalls).Single().FilePath, Is.EqualTo("C:\\work\\handoff.md"));
    }

    [Test]
    public async Task PreToolUseDeny_PreventsTheToolCallAndRecordsTheReason()
    {
        TestHook hook = new(_session.Root);
        hook.ReplyOnce("PreToolUse", stdout: """{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"deny","permissionDecisionReason":"Not on this card."}}""");
        _session.WriteScenario("""{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"rm -rf build"}}]}]}""");

        int exitCode = await _session.RunAsync("-p", "--session-id", SessionId, "--settings", hook.Settings("PreToolUse", "PostToolUse"), "hello");

        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        JsonObject denied = _session.Received(SessionId).Single(line => Kind(line) == "tool-denied");
        Assert.That((string?)denied["tool"], Is.EqualTo("Bash"));
        Assert.That((string?)denied["reason"], Is.EqualTo("Not on this card."));
        Assert.That(hook.Runs().Select(run => (string?)run.Payload["hook_event_name"]), Is.EqualTo(new[] { "PreToolUse" }));
        RecordingObserver observer = await Follow(SessionId);
        Assert.That(observer.Lines.SelectMany(line => line.ToolResults).Single().IsError, Is.True);
    }

    [Test]
    public async Task TypedPrompt_ThroughTheControlFileRunsATurn()
    {
        _session.Start("--session-id", SessionId, "hello");
        await _session.WaitForStatusAsync(SessionId, "idle");

        _session.SendPrompt(SessionId, "and another thing");

        await _session.WaitForReceivedAsync(SessionId, "the typed prompt", line => (string?)line["text"] == "and another thing");
        await _session.WaitForAsync("a second turn to finish",
            () => _session.TranscriptLines(SessionId).Count(line => (string?)line["subtype"] == "turn_duration") == 2 ? "done" : null);
    }

    [Test]
    public async Task Interrupt_EndsTheTurnEarlyWithoutAStopHook()
    {
        TestHook hook = new(_session.Root);
        _session.WriteScenario("""{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true},{"name":"Read"}]}]}""");
        _session.Start("--session-id", SessionId, "--settings", hook.Settings("Stop"), "hello");
        await _session.WaitForStatusAsync(SessionId, "busy");

        _session.SendInterrupt(SessionId);

        await _session.WaitForReceivedAsync(SessionId, "the interrupt", line => Kind(line) == "interrupt");
        await _session.WaitForStatusAsync(SessionId, "idle");
        Assert.That(hook.Runs(), Is.Empty);
        Assert.That(_session.TranscriptLines(SessionId).Count(line => line.ToJsonString().Contains("\"tool_use\"")), Is.EqualTo(1));
    }

    [Test]
    public async Task ExitLine_EndsTheSessionCleanlyAndRemovesTheRegistryFile()
    {
        _session.Start("--session-id", SessionId, "hello");
        LiveSession live = await _session.WaitForStatusAsync(SessionId, "idle");
        string registryFile = Path.Combine(_session.SessionsDirectory, $"{live.Pid}.json");
        Assert.That(File.Exists(registryFile), Is.True);

        _session.SendExit(SessionId);

        Assert.That(await _session.WaitForExitAsync(), Is.Zero);
        Assert.That(File.Exists(registryFile), Is.False);
    }

    [Test]
    public async Task Received_RecordsTheOpeningPromptAndTheTheseusVariables()
    {
        _session.Environment["THESEUS_CARD"] = "card-9";

        await _session.RunAsync("-p", "--session-id", SessionId, "Open with this.");

        IReadOnlyList<JsonObject> received = _session.Received(SessionId);
        Assert.That(received.Where(line => Kind(line) == "prompt").Select(line => (string?)line["text"]), Is.EqualTo(new[] { "Open with this." }));
        Assert.That(received.Any(line => Kind(line) == "environment" && (string?)line["name"] == "THESEUS_CARD" && (string?)line["value"] == "card-9"), Is.True);
        Assert.That(received, Has.All.Matches<JsonObject>(line => line["time"] is not null));
    }

    [Test]
    public async Task CallToolServer_CallsTheToolOverHttpAndRecordsTheResult()
    {
        string directory = Path.Combine(_session.Root, "mcp");
        McpHandler handler = new(
            WorkTimeTools.Create(
                new WorkLog(Path.Combine(directory, "work.jsonl")),
                key => new Workstream(key, "Sample card", "#208DD7", false, directory, [], "Begin the work.", 0, "Doing", false, false, false,
                    SessionId, [], Path.Combine(directory, "STATUS.md"), DateTimeOffset.UtcNow),
                key => Path.Combine(directory, "workstreams", $"{key}.json"),
                () => [],
                new Theseus.Tests.Mcp.RecordingCardIssues(),
                new Theseus.Tests.Mcp.CountingRefreshRequests(),
                () => DateTimeOffset.UtcNow),
            sessionId => new McpSession(sessionId, "sample-card", "Sample card"));
        int port = FreePort();
        await using McpHttpServer server = new(handler, port);
        Assert.That(server.Start(), Is.True, "the tool server could not listen on localhost");
        _session.WriteScenario("""{"steps":[{"type":"call-tool-server","name":"whoami","arguments":{}}]}""");

        int exitCode = await _session.RunAsync("-p", "--session-id", SessionId, "hello", "--mcp-config", TheseusMcp.ConfigJson(port, SessionId));

        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        JsonObject result = _session.Received(SessionId).Single(line => Kind(line) == "tool-server-result");
        Assert.That((string?)result["server"], Is.EqualTo(TheseusMcp.ServerName));
        Assert.That(result["result"]!.ToJsonString(), Does.Contain("sample-card"));
    }

    [Test]
    public async Task CallToolServer_StartWorkPutsTheIssueOnTheAssembledCard()
    {
        string directory = Path.Combine(_session.Root, "mcp");
        PlanStore plans = new(Path.Combine(directory, "workstreams"));
        BoardStore board = new(Path.Combine(directory, "board.json"));
        PlanWorkstreams workstreams = new(plans, board, new SettingsStore(Path.Combine(directory, "settings.json"), Path.Combine(directory, "workstreams")));
        plans.Write("sample-card", new SessionPlan(1, "Sample card", "#208DD7", directory, [], SessionId, "2026-09-17T09:00:00", "Begin the work."));
        McpHandler handler = new(
            WorkTimeTools.Create(
                new WorkLog(Path.Combine(directory, "work.jsonl")),
                _ => null,
                plans.PathFor,
                () => [],
                new BoardCardIssues(workstreams.Read, board, (_, _, _) => Task.CompletedTask, () => DateTimeOffset.UtcNow),
                new Theseus.Tests.Mcp.CountingRefreshRequests(),
                () => DateTimeOffset.UtcNow),
            sessionId => new McpSession(sessionId, "sample-card", "Sample card"));
        int port = FreePort();
        await using McpHttpServer server = new(handler, port);
        Assert.That(server.Start(), Is.True, "the tool server could not listen on localhost");
        _session.WriteScenario("""{"steps":[{"type":"call-tool-server","name":"start_work","arguments":{"issue":"abc-123"}}]}""");

        int exitCode = await _session.RunAsync("-p", "--session-id", SessionId, "hello", "--mcp-config", TheseusMcp.ConfigJson(port, SessionId));

        Assert.That(exitCode, Is.Zero, _session.Diagnostics());
        Assert.That(workstreams.Read().Single().JiraKeys, Is.EqualTo(new[] { "ABC-123" }));
    }

    private async Task<RecordingObserver> Follow(string sessionId)
    {
        TranscriptFollower follower = new(Path.Combine(_session.ClaudeHome, "projects"), Path.Combine(_session.DataDirectory, "offsets.json"), TranscriptFollower.OpenShared);
        RecordingObserver observer = new();
        follower.Subscribe(observer);
        follower.Follow(sessionId);
        await follower.PumpAsync(CancellationToken.None);

        Assert.That(observer.MalformedLines, Is.Empty);

        return observer;
    }

    private static bool IsPrompt(JsonObject line) =>
        (string?)line["type"] == "user" && line["message"]?["content"] is JsonValue && line["isMeta"] is null && line["isCompactSummary"] is null;

    private static string? Kind(JsonObject line) => (string?)line["kind"];

    private static void AssertKeys(JsonObject payload, string[] expected) =>
        Assert.That(payload.Select(property => property.Key).Order(StringComparer.Ordinal), Is.EqualTo(expected.Order(StringComparer.Ordinal)),
            $"payload keys of {payload["hook_event_name"]}");

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }
}
