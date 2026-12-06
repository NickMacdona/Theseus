using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Locks;
using Theseus.Model.Mcp;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Running;
using Theseus.Model.Settings;
using Theseus.Model.Stopping;
using Theseus.Tests.ViewModels;
using Theseus.Infrastructure.Persistence.Method;
using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Markdown;
using Theseus.Model.Method;

namespace Theseus.Tests.Performance;

/// <summary>
/// The operations the speed budgets cover, built over one data folder with
/// the real stores, so a budget times the code Theseus runs. Each is a step of a refresh or a call a session makes, or
/// one of the plan's hot spots. The shell is built only for its projects step, over a copy, with no live session.
/// </summary>
internal sealed class PerformanceMeasures : IDisposable
{
    /// <summary>How often one refresh reads the settings today (the plan's hot spot table).</summary>
    public const int SettingsReadsPerPass = 86;

    /// <summary>A lock check takes microseconds, too short to time alone, so a run is this many.</summary>
    public const int LockChecksPerRun = 200;

    private readonly DataFolderPaths _paths;
    private readonly SettingsStore _settings;
    private readonly BoardStore _boardStore;
    private readonly BoardViewModel _board;
    private int _changes;
    private ProjectsStepMeasure? _projectsStep;
    private DiagramReportMeasure? _diagramReport;
    private OverviewReportMeasure? _overviewReport;

    public PerformanceMeasures(DataFolderPaths paths)
    {
        _paths = paths;
        _settings = new SettingsStore(paths.Settings);
        _boardStore = new BoardStore(paths.Board);
        _board = new BoardViewModel(new PlanStore(paths.Plans), _boardStore, _settings);
        _board.Refresh();
        Mcp = new McpHandler(
            new WorkLog(paths.Work),
            () => [],
            sessionId => new RunLog(paths.Runs).Read().LastOrDefault(run => run.ClaudeSessionId == sessionId) is { } run
                ? new McpSession(sessionId, run.WorkstreamKey, run.TabTitle)
                : new McpSession(sessionId, "card-000", "Workstream 0"),
            () => DateTimeOffset.UtcNow);
        LockBook book = new(new LockStateStore(Path.Combine(paths.Locks, "locks.json")),
            new LockHistory(Path.Combine(paths.Locks, "locks-history.jsonl")), new AlwaysAlive(), new SystemClock());
        Locks = new LockHttpApi(book, () => DateTimeOffset.UtcNow);
        LockToken = JsonNode.Parse(Locks.Handle("POST", "request",
            """{"lock":"llama","who":"poller","purpose":"measure","mode":"session","sessionId":"poller-session"}""").Body ?? "{}")!["token"]!
            .GetValue<string>();
    }

    /// <summary>The MCP handler, as the app builds it: each call finds its session in runs.jsonl.</summary>
    public McpHandler Mcp { get; }

    /// <summary>The lock endpoint's handler over a book in the data folder.</summary>
    public LockHttpApi Locks { get; }

    /// <summary>The token of the lock the measures hold, for a check.</summary>
    public string LockToken { get; }

    /// <summary>The cards on the board.</summary>
    public IReadOnlyList<WorkstreamCardViewModel> Cards => [.. _board.Cards];

    /// <summary>Every measure, by its budget name.</summary>
    public IReadOnlyList<Measure> All() =>
    [
        new("board refresh", _board.Refresh),
        new("card change", _board.Refresh) { Before = ChangeOneCard },
        new("project catalog", () => new ProjectFileRepository().ReadAll(_paths.Projects)),
        new("project views", BuildProjectViews),
        new("runs read", () => new RunLog(_paths.Runs).Read()),
        new("ledger read", () => new RunLedger(_paths.Ledger).Read()),
        new($"settings read x{SettingsReadsPerPass}", ReadSettingsAsOnePassDoes),
        new("handoff search", SearchHandoffs),
        new("mcp tool", () => Mcp.Handle("session-1", ToolCall("whoami"), null)),
        new($"lock check x{LockChecksPerRun}", CheckTheLock),
        (_projectsStep ??= new ProjectsStepMeasure(_paths)).Measure("projects step"),
        new("start-up snapshot", () => new DataSnapshots(_paths.Root).Take("start-up")),
        (_diagramReport ??= new DiagramReportMeasure()).Measure("report with three diagrams"),
        (_overviewReport ??= new OverviewReportMeasure()).Measure("overview of a Theseus-sized project"),
        new("method screen open", OpenTheMethodScreen),
    ];

    public void Dispose()
    {
        _projectsStep?.Dispose();
        _diagramReport?.Dispose();
        _overviewReport?.Dispose();
    }

    /// <summary>
    /// A fixed piece of work that budgets are expressed in units of: serialising and parsing runs in memory. It does no
    /// file work, whose cost swings with the disk cache from run to run, far more than the code being measured.
    /// </summary>
    public static Measure Calibration()
    {
        List<SessionRun> runs = [.. Enumerable.Range(0, 2000).Select(index => new SessionRun(Guid.NewGuid(), $"session-{index}",
            $"card-{index}", "folder", null, SessionLaunchMode.Resume, "Carry on.", "Title", "#208DD7", DateTimeOffset.UnixEpoch,
            null, index, index, null, SessionExitReason.Unknown))];

        return new Measure("calibration", () =>
            _ = JsonSerializer.Deserialize<List<SessionRun>>(JsonSerializer.Serialize(runs, TheseusJson.Compact), TheseusJson.Compact));
    }

    /// <summary>A tools/call request body.</summary>
    public static string ToolCall(string tool) => new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = 1,
        ["method"] = "tools/call",
        ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = new JsonObject() },
    }.ToJsonString();

    // What opening the Method window does off the window's thread: this repository's method read whole and made into
    // pages, and the overview, the page it opens on, parsed for drawing.
    private static void OpenTheMethodScreen()
    {
        IReadOnlyList<MethodPage> pages = new MethodPages().Of(
            new MethodReading(new MethodFolderFiles()).Read(new Theseus.Tests.Architecture.SourceTree().Root));
        _ = MarkdownParser.Blocks(pages[0].Markdown);
    }

    private void ChangeOneCard()
    {
        _changes++;
        List<WorkstreamSidecar> sidecars = [.. _boardStore.Read()];
        sidecars[0] = sidecars[0] with { Column = _changes % 2 == 0 ? "New" : "In progress", UpdatedUtc = DateTimeOffset.UtcNow };
        _boardStore.Write(sidecars);

        // The first read of a file just written waits on the virus scanner, which swung this measure by half between
        // runs; the scan is not the board's cost, so it is paid here, untimed.
        _boardStore.Read();
    }

    private void CheckTheLock()
    {
        string body = $$"""{"token":"{{LockToken}}"}""";

        for (int check = 0; check < LockChecksPerRun; check++)
        {
            Locks.Handle("POST", "check", body);
        }
    }

    private void ReadSettingsAsOnePassDoes()
    {
        for (int read = 0; read < SettingsReadsPerPass; read++)
        {
            _settings.Read();
        }
    }

    private void SearchHandoffs()
    {
        foreach (WorkstreamCardViewModel card in _board.Cards.Where(card => !card.Workstream.IsArchived))
        {
            HandoffPath.For(card.Workstream);
        }
    }

    private void BuildProjectViews()
    {
        MemorySettingsStore settings = new();
        ProjectCommands actions = new(_ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { });
        List<KanbanProjectSource> sources = [.. new ProjectFileRepository().ReadAll(_paths.Projects).Where(reading => reading.IsReadable)
            .Select(reading => new KanbanProjectSource(reading.Name, reading.File!.Title,
                ProjectViewModel.Build(reading, PiecesOfWork.Build(reading, _ => null, [], []), new LinkStatus([], []), [], settings,
                    actions)))];

        KanbanViewModel.Build(sources, settings, _ => null, _ => { }, (_, _) => { });
    }

    private sealed class AlwaysAlive : ILockLiveness
    {
        public string? StartOf(int processId) => "start";

        public bool IsSessionAlive(string sessionId) => true;
    }
}
