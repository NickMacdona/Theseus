using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.AgentTime;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Liveness;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.AgentTime;

/// <summary>Synthetic transcript lines for timing. Every id, path and text is invented.</summary>
internal static class TimeLines
{
    public static readonly DateTimeOffset Start = new(2026, 3, 10, 9, 0, 0, TimeSpan.Zero);

    private static int _next;

    public static DateTimeOffset At(double minutes) => Start.AddMinutes(minutes);

    public static string Prompt(double minutes, string text = "Rename the widget.") =>
        Line("user", minutes, new JsonObject { ["role"] = "user", ["content"] = text });

    public static string Meta(double minutes) =>
        Line("user", minutes, new JsonObject { ["role"] = "user", ["content"] = "Text injected for the session." },
            line => line["isMeta"] = true);

    public static string Assistant(double minutes, params (string Name, string? File, string? Command)[] tools)
    {
        JsonArray content = [new JsonObject { ["type"] = "text", ["text"] = "Working." }];

        foreach ((string name, string? file, string? command) in tools)
        {
            JsonObject input = [];

            if (file is not null)
            {
                input["file_path"] = file;
            }

            if (command is not null)
            {
                input["command"] = command;
            }

            content.Add(new JsonObject { ["type"] = "tool_use", ["id"] = $"tool-{Interlocked.Increment(ref _next)}", ["name"] = name, ["input"] = input });
        }

        return Line("assistant", minutes, new JsonObject { ["role"] = "assistant", ["model"] = "model-large-1", ["content"] = content });
    }

    public static string ToolResult(double minutes) =>
        Line("user", minutes, new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = "tool-0", ["content"] = "ok" }),
        });

    public static string TurnDuration(double minutes, double durationMinutes) =>
        Line("system", minutes, null, line =>
        {
            line["subtype"] = "turn_duration";
            line["durationMs"] = (long)(durationMinutes * 60_000);
        });

    public static string CompactBoundary(double minutes) =>
        Line("system", minutes, null, line => line["subtype"] = "compact_boundary");

    public static string CompactSummary(double minutes) =>
        Line("user", minutes, new JsonObject { ["role"] = "user", ["content"] = "Summary of the conversation so far." },
            line => line["isCompactSummary"] = true);

    public static string Bookkeeping(double minutes) =>
        Line("system", minutes, null, line => line["subtype"] = "away_summary");

    /// <summary>The same line as a sub-agent would write it.</summary>
    public static string ForAgent(string line, string agentId)
    {
        JsonObject parsed = JsonNode.Parse(line)!.AsObject();
        parsed["agentId"] = agentId;
        parsed["isSidechain"] = true;

        return parsed.ToJsonString();
    }

    public static IReadOnlyList<TranscriptLine> Parse(params string[] lines)
    {
        List<TranscriptLine> parsed = [];
        long offset = 0;

        foreach (string line in lines)
        {
            parsed.Add(TranscriptLine.TryParse(line, offset)!);
            offset += line.Length + 1;
        }

        return parsed;
    }

    private static string Line(string type, double minutes, JsonObject? message, Action<JsonObject>? extra = null)
    {
        JsonObject line = new()
        {
            ["type"] = type,
            ["uuid"] = $"line-{Interlocked.Increment(ref _next)}",
            ["timestamp"] = At(minutes).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture),
            ["sessionId"] = "session",
        };

        if (message is not null)
        {
            line["message"] = message;
        }

        extra?.Invoke(line);

        return line.ToJsonString();
    }
}

internal sealed class MutableClock(DateTimeOffset now) : ISystemClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

internal sealed class ListRunLog : IRunLog
{
    public List<SessionRun> Runs { get; } = [];

    public int Reads { get; private set; }

    public void Append(SessionRun run) => Runs.Add(run);

    public void AppendEnd(RunEnd end)
    {
    }

    public IReadOnlyList<SessionRun> Read()
    {
        Reads++;

        return [.. Runs];
    }
}

/// <summary>
/// The Time feature's logic over a temp folder: the real follower over synthetic transcripts, real
/// card files, an injected clock and time zone. Every tracker it makes is stopped before its
/// folder is deleted: a catch-up left running saves into the folder while it is being deleted.
/// </summary>
internal sealed class TimeBed : IAsyncDisposable
{
    public const string Card = "sample-card";

    public const string SessionA = "aaaaaaaa-1111-4222-8333-444455556666";

    public const string SessionB = "bbbbbbbb-1111-4222-8333-444455556666";

    private const string Project = "C--work-sample-repo";

    private readonly List<AgentTimeTracker> _trackers = [];

    public TimeBed(TimeZoneInfo? zone = null, AgentTimeRules? rules = null)
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-time-{Guid.NewGuid():N}");
        Paths = new TheseusPaths(Path.Combine(Root, "data"), Path.Combine(Root, "claude"));
        TimePaths = new AgentTimePaths(Paths.DataDirectory);
        Sleep = new SleepLog(SleepFile);
        Directory.CreateDirectory(Paths.DataDirectory);
        Directory.CreateDirectory(Path.Combine(Paths.ProjectsDirectory, Project));

        Clock = new MutableClock(TimeLines.At(600));
        Rules = rules ?? AgentTimeRules.Default;
        Store = new CardDataStore(Paths.CardsRoot);
        Follower = NewFollower();
        Tracker = NewTracker(Follower);
        Follower.Subscribe(Tracker);
        CardTimes = new CardTimeStore(Store);
        Service = new AgentTimeService(Tracker, CardTimes, new AttendedTimeReader(Paths.AttentionFile),
            Sleep, Runs, Clock, zone ?? TimeZoneInfo.Utc);
        Ledger = new TimeExportLedger(TimePaths.ExportLedgerFile);
        Exporter = new TimeExporter(Service, Ledger, TimePaths, Clock);
    }

    public string Root { get; }

    public TheseusPaths Paths { get; }

    public AgentTimePaths TimePaths { get; }

    public string SleepFile => SleepLog.PathIn(Paths);

    public SleepLog Sleep { get; }

    public MutableClock Clock { get; }

    public AgentTimeRules Rules { get; }

    public CardDataStore Store { get; }

    public TranscriptFollower Follower { get; private set; }

    public AgentTimeTracker Tracker { get; private set; }

    public CardTimeStore CardTimes { get; }

    public AgentTimeService Service { get; }

    public TimeExportLedger Ledger { get; }

    public TimeExporter Exporter { get; }

    public ListRunLog Runs { get; } = new();

    public static Workstream CardOf(string key, string? sessionId, params string[] issueKeys) =>
        new(key, "Sample card", "#208DD7", false, "<root>", [], "Carry on.", 0, "Doing", false, false, false, sessionId,
            issueKeys, null, DateTimeOffset.UnixEpoch);

    public TranscriptFollower NewFollower() => new(Paths.ProjectsDirectory, Paths.TranscriptOffsetsFile, TranscriptFollower.OpenShared);

    public AgentTimeTracker NewTracker(ITranscriptFollower follower)
    {
        AgentTimeTracker tracker = new(follower, Store, Rules, Clock);
        _trackers.Add(tracker);

        return tracker;
    }

    public string TranscriptPath(string sessionId) => Path.Combine(Paths.ProjectsDirectory, Project, sessionId + ".jsonl");

    public void WriteSession(string sessionId, params string[] lines) =>
        File.AppendAllText(TranscriptPath(sessionId), string.Concat(lines.Select(line => line + "\n")));

    /// <param name="folder">Under the session's sub-agents folder; null for a direct sub-agent.</param>
    /// <param name="finished">Null writes no meta file.</param>
    public void WriteSubAgent(string sessionId, string agentId, string? folder, bool? finished, params string[] lines)
    {
        string directory = Path.Combine(Paths.ProjectsDirectory, Project, sessionId, "subagents", folder ?? string.Empty);
        Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory, $"agent-{agentId}.jsonl"),
            string.Concat(lines.Select(line => TimeLines.ForAgent(line, agentId) + "\n")));

        if (finished is { } done)
        {
            JsonObject meta = new() { ["agentType"] = "general-purpose", ["description"] = $"Agent {agentId}", ["toolUseId"] = "tool-task-1" };

            if (done)
            {
                meta["finished"] = true;
            }

            File.WriteAllText(Path.Combine(directory, $"agent-{agentId}.meta.json"), meta.ToJsonString());
        }
    }

    public void AddRun(string cardKey, string sessionId, DateTimeOffset startedUtc, SessionLaunchMode mode = SessionLaunchMode.FirstRun,
        string? forkedFromSessionId = null) =>
        Runs.Append(new SessionRun(Guid.NewGuid(), sessionId, cardKey, "<root>", null, mode, string.Empty, string.Empty, "#208DD7",
            startedUtc, null, null, null, null, SessionExitReason.Unknown)
        {
            ForkedFromSessionId = forkedFromSessionId,
        });

    public void WriteAttention(params AttentionInterval[] intervals) => new AttentionLog(Paths.AttentionFile).Append(intervals);

    /// <summary>Records a sleep the way the board does: through the sleep log the time service reads.</summary>
    public void WriteSleep(DateTimeOffset start, DateTimeOffset end) =>
        Assert.That(Sleep.RecordAsync(new SleepInterval(start, end, SleepInterval.PowerSource), CancellationToken.None).GetAwaiter().GetResult(),
            Is.True, "the sleep overlaps one already recorded");

    /// <summary>
    /// One refresh as the board does it: the pump follows each card's current session, the tracker
    /// catches up in the background, and the figures are read once it has.
    /// </summary>
    public async Task<IReadOnlyList<CardTimeFigures>> RefreshAsync(params Workstream[] cards)
    {
        await Service.RefreshAsync(cards, CancellationToken.None);
        await Tracker.WhenIdleAsync();

        foreach (Workstream card in cards)
        {
            if (card.LastSessionId is { } current)
            {
                Follower.Follow(current);
            }
        }

        await Follower.PumpAsync(CancellationToken.None);

        return await Service.RefreshAsync(cards, CancellationToken.None);
    }

    public async Task<CardTimeFigures> FiguresAsync(Workstream card) => (await RefreshAsync(card)).Single();

    public async ValueTask DisposeAsync()
    {
        foreach (AgentTimeTracker tracker in _trackers)
        {
            await tracker.DisposeAsync();
        }

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
