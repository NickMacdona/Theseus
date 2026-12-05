using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Board;
using Theseus.Model.Domain;
using Theseus.Model.Launching;
using Theseus.Model.Messaging;
using Theseus.Model.Persistence;
using Theseus.Model.Running;
using Theseus.Model.Sessions;
using Theseus.Model.Settings;
using Theseus.Model.Stopping;
using Theseus.Model.Terminal;
using Theseus.Tests.Duties;
using Theseus.ViewModels.Ports;
using Theseus.Infrastructure.Persistence.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The real shell and launch coordinator, built as the app builds them but over temporary folders and fakes: nothing
/// is read from or written to this machine's own data, Claude Code folders or terminals. The plan, board and run
/// stores are the real ones, wrapped to count every call, so a test can show a step touched none of them.
/// </summary>
internal sealed class ShellFixture : IDisposable
{
    /// <summary>A process id no Windows process can have, so nothing can ever be typed into a real console.</summary>
    public const int NoSuchProcess = 2147483644;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"theseus-shell-{Guid.NewGuid():N}");
    private readonly CountingPlans _plans;
    private readonly CountingBoard _board;
    private readonly CountingRuns _runs;
    private readonly FakeRegistry _registry = new();

    /// <summary>Builds the shell over empty temporary folders, with the clock at <paramref name="now"/>.</summary>
    public ShellFixture(DateTimeOffset now)
        : this(now, copyOf: null)
    {
    }

    /// <summary>
    /// Builds the shell over a copy of a data folder, its plans and its projects (<paramref name="copyOf"/> holds
    /// <c>data</c>, <c>plans</c> and <c>projects</c>), with no live session; over empty folders when it is null.
    /// </summary>
    public ShellFixture(DateTimeOffset now, string? copyOf)
    {
        Clock = new DutyTestClock(now);
        Folders = new ShellFolders(
            Folder("data"), Folder("install"), Folder("claude"), Path.Combine(_root, "claude.json"),
            Folder("stop-requests"), Folder("tells"), Folder("owner-questions"), Folder("permission-prompts"),
            Folder("claude-projects"), Folder("holdouts"), Path.Combine(_root, "claude", "settings.json"));
        Settings = new MemorySettingsStore { Settings = TheseusSettings.Default with { PlanDirectory = Folder("plans") } };

        if (copyOf is not null)
        {
            Copy(Path.Combine(copyOf, "data"), Folders.Data);
            Copy(Path.Combine(copyOf, "plans"), Settings.Settings.PlanDirectory);
            string projects = Folder("projects");
            Copy(Path.Combine(copyOf, "projects"), projects);
            Settings.Settings = new SettingsStore(Path.Combine(Folders.Data, "settings.json")).Read() with
            {
                PlanDirectory = Settings.Settings.PlanDirectory,
                ProjectsFolder = projects,
            };
        }
        _plans = new CountingPlans(new PlanStore(Settings.Settings.PlanDirectory));
        _board = new CountingBoard(new BoardStore(Path.Combine(Folders.Data, "board.json")));
        _runs = new CountingRuns(new RunLog(Path.Combine(Folders.Data, "runs.jsonl")));
        Stores = new ShellStores(Folders, new DataFiles(Folders.Data), Clock, new StoreHealth(), new ProjectFileRepository(),
            new ProjectFolderWatcher(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1.5)));
        string launcher = Path.Combine(Folders.Install, "Theseus.Launcher.exe");
        File.WriteAllText(launcher, string.Empty);

        Launcher = new LaunchCoordinator(Sink, new FakeTerminals(), new FakeClaude(), new FakeSessionIds(), _runs, Clock,
            $"theseus-test-{Guid.NewGuid():N}", launcher, Settings, Processes);
        BoardViewModel board = new(_plans, _board, Settings);
        Shell = new ShellViewModel(board, new SessionsViewModel(_registry, new FakeTitles()), Settings, Launcher, _plans, _runs,
            new FakeTodos(), new FakeColours(), new RunEndings(now), Folders, Stores, Clock, Dispatcher);
    }

    /// <summary>The shell under test.</summary>
    public ShellViewModel Shell { get; }

    /// <summary>The launch coordinator the shell starts cards through.</summary>
    public LaunchCoordinator Launcher { get; }

    /// <summary>The folders the shell was given.</summary>
    public ShellFolders Folders { get; }

    /// <summary>The stores the shell was given.</summary>
    public ShellStores Stores { get; }

    /// <summary>The clock the shell and the launcher read.</summary>
    public DutyTestClock Clock { get; }

    /// <summary>The settings, in memory.</summary>
    public MemorySettingsStore Settings { get; }

    /// <summary>Work the shell queued for the UI thread, run only when a test says.</summary>
    public QueuedDispatcher Dispatcher { get; } = new();

    /// <summary>Every process the launcher asked to start; none is started.</summary>
    public RecordingProcesses Processes { get; } = new();

    /// <summary>What the launcher told the board about its launches.</summary>
    public RecordingSink Sink { get; } = new();

    /// <summary>Calls made to the plan, board and run stores since the last <see cref="ResetCounts"/>.</summary>
    public int StoreCalls => _plans.Calls + _board.Calls + _runs.Calls;

    /// <summary>The runs the launcher recorded.</summary>
    public IReadOnlyList<SessionRun> Runs => _runs.Read();

    /// <summary>Puts a card on the board, in a working folder that exists, as the board's own files would hold it.</summary>
    public string Card(string key, string? lastSessionId = null)
    {
        string work = Folder(Path.Combine("work", key));
        _plans.Write(key, new SessionPlan(1, $"Card {key}", "#208DD7", work, [], null, Clock.UtcNow.ToString("O"), "Carry on."));
        _board.Write([.. _board.Read(), new WorkstreamSidecar(key, "New", false, false, false, true, [], null, lastSessionId,
            Clock.UtcNow, Clock.UtcNow) { Area = string.Empty }]);

        return work;
    }

    /// <summary>Says a Claude Code session is running, as the session registry would.</summary>
    public void Live(string sessionId, string status, DateTimeOffset since) =>
        _registry.Sessions.Add(new LiveSession(NoSuchProcess, sessionId, null, $"tab-{Guid.NewGuid():N}", status, "cli", since,
            Clock.UtcNow, since));

    /// <summary>Registers Theseus's stop hook in the temporary Claude Code settings, so a stop is asked of the session.</summary>
    public void InstallHook() =>
        File.WriteAllText(Folders.HookSettings, HookInstallation.Snippet(Path.Combine(Folders.Install, "Theseus.Hook.exe")));

    /// <summary>Starts counting store calls again from nothing.</summary>
    public void ResetCounts()
    {
        _plans.Calls = 0;
        _board.Calls = 0;
        _runs.Calls = 0;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void Copy(string from, string to)
    {
        foreach (string directory in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(directory.Replace(from, to, StringComparison.OrdinalIgnoreCase));
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, file.Replace(from, to, StringComparison.OrdinalIgnoreCase), overwrite: true);
        }
    }

    private string Folder(string name)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);

        return path;
    }

    /// <summary>Queues what the shell posts to the UI thread.</summary>
    public sealed class QueuedDispatcher : IUiDispatcher
    {
        private readonly Queue<Action> _queued = new();

        /// <summary>How many posts wait.</summary>
        public int Waiting => _queued.Count;

        /// <inheritdoc />
        public void Post(Action action) => _queued.Enqueue(action);

        /// <inheritdoc />
        public void PostAfterLayout(Action action) => _queued.Enqueue(action);

        /// <inheritdoc />
        public void PostWhenIdle(Action action) => _queued.Enqueue(action);

        /// <summary>Runs what waits, and what that queues in turn; how many it ran.</summary>
        public int RunAll()
        {
            int ran = 0;

            while (_queued.TryDequeue(out Action? action))
            {
                action();
                ran++;
            }

            return ran;
        }
    }

    /// <summary>Records each process start and starts nothing.</summary>
    public sealed class RecordingProcesses : IProcessRunner
    {
        /// <summary>The starts asked for, in order.</summary>
        public List<ProcessStartRequest> Started { get; } = [];

        /// <inheritdoc />
        public IProcessHandle Start(ProcessStartRequest request)
        {
            Started.Add(request);

            return new NoProcess();
        }

        private sealed class NoProcess : IProcessHandle
        {
            public int ProcessId => NoSuchProcess;

            public int WaitForExit() => 0;

            public void Dispose()
            {
            }
        }
    }

    /// <summary>Records what the launcher reports.</summary>
    public sealed class RecordingSink : ILaunchEventSink
    {
        /// <summary>Each report, as a line.</summary>
        public List<string> Said { get; } = [];

        public void ShimConnected(string ticket, int shimProcessId) => Said.Add("connected");

        public void TicketRefused(string ticket, string reason) => Said.Add($"refused: {reason}");

        public void TicketLapsed(string ticket, string workstreamKey) => Said.Add($"lapsed: {workstreamKey}");

        public void Started(string ticket, StartedPayload payload) => Said.Add("started");

        public void Reminted(string ticket, RemintedPayload payload) => Said.Add("reminted");

        public void Exited(string ticket, ExitedPayload payload) => Said.Add("exited");

        public void Disconnected(string ticket) => Said.Add("disconnected");
    }

    private sealed class CountingPlans(ISessionPlanFiles inner) : ISessionPlanFiles
    {
        public int Calls { get; set; }

        public IReadOnlyList<string> Keys() => Count(inner.Keys);

        public string PathFor(string key) => inner.PathFor(key);

        public SessionPlan? TryRead(string key) => Count(() => inner.TryRead(key));

        public void Write(string key, SessionPlan plan) => Count(() => inner.Write(key, plan));

        public void Delete(string key) => Count(() => inner.Delete(key));

        private T Count<T>(Func<T> call)
        {
            Calls++;

            return call();
        }

        private void Count(Action call)
        {
            Calls++;
            call();
        }
    }

    private sealed class CountingBoard(IBoardRepository inner) : IBoardRepository
    {
        public int Calls { get; set; }

        public IReadOnlyList<WorkstreamSidecar> Read()
        {
            Calls++;

            return inner.Read();
        }

        public void Write(IReadOnlyList<WorkstreamSidecar> sidecars)
        {
            Calls++;
            inner.Write(sidecars);
        }
    }

    private sealed class CountingRuns(IRunLog inner) : IRunLog
    {
        public int Calls { get; set; }

        public void Append(SessionRun run)
        {
            Calls++;
            inner.Append(run);
        }

        public void AppendEnd(RunEnd end)
        {
            Calls++;
            inner.AppendEnd(end);
        }

        public IReadOnlyList<SessionRun> Read()
        {
            Calls++;

            return inner.Read();
        }
    }

    private sealed class FakeRegistry : IClaudeSessionRegistry
    {
        public List<LiveSession> Sessions { get; } = [];

        public SessionRegistrySnapshot Read() => new([.. Sessions], 0, 0);
    }

    private sealed class FakeTitles : IConsoleTitleReader
    {
        public string? Read(int processId) => null;
    }

    private sealed class FakeTodos : ISessionTodoReader
    {
        public IReadOnlyList<SessionTodo> Read(string? sessionId) => [];
    }

    private sealed class FakeColours : ITabColourAllocator
    {
        public string Allocate(ColourAllocationState state) => "#208DD7";
    }

    private sealed class FakeTerminals : ITerminalResolver
    {
        public TerminalResolution Resolve() => new(@"C:\terminal\wt.exe", TerminalSource.RunningInstance, 1);
    }

    private sealed class FakeClaude : IClaudeLocator
    {
        public string? Locate() => @"C:\claude\claude.exe";
    }

    private sealed class FakeSessionIds : ISessionIdFactory
    {
        private int _next;

        public string Create() => $"00000000-0000-0000-0000-{++_next:D12}";
    }
}
