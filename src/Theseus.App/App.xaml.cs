using System.IO;
using System.Windows;
using Theseus.App.Features;
using Theseus.App.Features.Inbox;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Transcripts;
using Theseus.Core.Mcp;
using Theseus.Core.Messaging;
using Theseus.Core.Persistence;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;
using Theseus.Core.Stopping;
using Theseus.Core.Usage;
using Theseus.Core.Terminal;

namespace Theseus.App;

/// <summary>Composition root. Everything the window needs is built here and nowhere else.</summary>
public partial class App : Application
{
    private LaunchCoordinator? _launcher;
    private SessionRegistryWatcher? _watcher;
    private UsageViewModel? _usage;
    private ResourcesViewModel? _resources;
    private AttentionSampler? _attention;
    private McpHttpServer? _mcp;
    private BoardRefresh? _refresh;
    private IReadOnlyList<ModuleStop> _moduleStops = [];

    /// <summary>Everything stopped at exit is given this long in all before the process ends anyway.</summary>
    private static readonly TimeSpan ExitLimit = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        TheseusPaths paths = TheseusPaths.FromEnvironment();

        Directory.CreateDirectory(paths.DataDirectory);
        TheseusLog.Start(paths.LogsDirectory);
        TheseusLog.Information(
            "Data folder {DataDirectory} ({DataOrigin}), Claude Code home {ClaudeHome} ({ClaudeHomeOrigin})",
            paths.DataDirectory, paths.DataDirectoryOrigin, paths.ClaudeHome, paths.ClaudeHomeOrigin);

        if (FocusRequest.SessionIdIn(e.Args) is { } wanted)
        {
            Focus(paths, wanted);
            Shutdown();
            return;
        }

        if (!SingleInstance.Claim())
        {
            Shutdown();

            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            TheseusLog.Error(args.Exception, "An unhandled exception reached the dispatcher");
            args.Handled = false;
        };

        var settings = new SettingsStore(paths.SettingsFile, paths.WorkstreamsDirectory);
        var current = settings.Read();

        Directory.CreateDirectory(current.PlanDirectory);

        var plans = new PlanStore(current.PlanDirectory);
        var boardStore = new BoardStore(paths.BoardFile);

        // Before the board is built, not after: it reads the settings this may rewrite.
        BoardMigration.Run(settings, boardStore, plans);

        var board = new BoardViewModel(plans, boardStore, settings);
        var sessions = new SessionsViewModel(
            new SessionRegistryReader(paths.SessionsDirectory, new ProcessProbe()),
            new ConsoleTitleReader());

        var runs = new RunLog(paths.RunsFile);
        var sink = new BoardLaunchEventSink(board, Dispatcher, runs);

        _launcher = new LaunchCoordinator(
            sink,
            new CachedTerminalResolver(new TerminalResolver(current.TerminalExecutablePath), new SystemClock()),
            new ClaudeLocator(current.ClaudeExecutablePath),
            new SessionIdFactory(),
            runs,
            new SystemClock(),
            ShimProtocol.DefaultPipeName,
            LauncherPath(paths),
            paths.ProjectsDirectory,
            settings,
            sink.Expect);

        ISystemClock clock = new SystemClock();
        MessageKinds messageKinds = new();
        FileSessionMailbox mailbox = new(paths.MailboxRoot, messageKinds);
        IStopRequestStore stopRequests = new MailboxStopRequests(mailbox, paths, clock);
        TranscriptFollower transcripts = new(paths, paths.TranscriptOffsetsFile);
        PackBinding pack = PackLoader.Load(current.PackDirectory);

        var shell = new ShellViewModel(board, sessions, settings, _launcher, plans, runs,
            new SessionTodoReader(paths.TasksDirectory), new TabColourAllocator(),
            new RunEndings(DateTimeOffset.UtcNow), paths, stopRequests);

        sink.StartLost = shell.Warn;

        if (PackReport.Blocking(pack) is { } invalidPack)
        {
            _launcher.Blocked = invalidPack;
            shell.Warn(invalidPack);
        }

        TheseusLog.Information("{Pack}", PackReport.Describe(pack));

        if (ChildSessionCheck.Warning() is { } warning)
        {
            TheseusLog.Warning("{Warning}", warning);
            shell.Warn(warning);
        }
        shell.Refresh();
        shell.ApplyTheme();

        _usage = new UsageViewModel(
            new OAuthUsageClient(new CredentialFileSource(paths.CredentialsFile), new SystemClock(), ClaudeCodeVersion),
            new UsagePollSchedule(new SystemClock()),
            new SystemClock());

        shell.Usage = _usage;

        _resources = new ResourcesViewModel(
            () => [.. shell.Board.Cards],
            sessionId => shell.Sessions.Find(sessionId)?.Pid,
            paths.ProjectsDirectory);
        shell.Resources = _resources;

        _attention = new AttentionSampler(
            () => [.. shell.Board.Cards.Select(card => card.Workstream)],
            new SessionRegistryReader(paths.SessionsDirectory, new ProcessProbe()),
            new Theseus.Core.Attention.AttentionLog(paths.AttentionFile));
        _attention.Start();

        CardFacetBoard facets = new();
        CardFacetPresenter presenter = new(board, facets);
        CardCleanup cleanup = new(new CardFolders(paths.CardsRoot), shell.Warn);

        board.CardRemoved += async (_, key) => await cleanup.RemovedAsync(key, CancellationToken.None);

        _refresh = new BoardRefresh(
            shell.Refresh,
            () => [.. board.Cards.Select(card => card.Workstream)],
            () => sessions.Snapshot.Live,
            new BoardSurface(facets, presenter, shell.Warn),
            new WpfUiDispatcher(Dispatcher),
            clock,
            BoardRefresh.DefaultPeriod);

        FeatureRegistry registry = new();
        WindowsOwnerDesktop desktop = new();
        new SharedServices(paths, clock, settings, plans, runs, stopRequests, board, sessions, shell, _refresh,
            mailbox, messageKinds, pack, transcripts, desktop, _launcher).AddTo(registry);

        registry.Run(FeatureModules.All);
        TheseusLog.Information("Registered feature modules: {Modules}",
            string.Join(", ", FeatureModules.All.Select(module => module.Name)));

        // Before anything can launch or enqueue: a message of a kind nobody registered is refused.
        foreach (MessageKindInfo kind in registry.Contributions<MessageKindInfo>())
        {
            messageKinds.Register(kind);
        }

        _launcher.Composer = new LaunchComposer(paths, LaunchComposer.HookBeside(_launcher.LauncherPath), clock);
        _launcher.Contributors = registry.Contributions<ILaunchContributor>();
        _launcher.Preparers = registry.Contributions<ILaunchPreparer>();

        _moduleStops = registry.Contributions<ModuleStop>();

        FeatureResources.Merge(registry, Resources);
        shell.Regions = ShellRegions.From(registry);

        // The session a request belongs to is found in the run log, off the UI thread, so a busy
        // board never keeps a session waiting on a tool call.
        McpHandler tools = new(
            registry.Contributions<IMcpTool>(),
            sessionId => runs.Read()
                .Where(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(run => run.StartedUtc)
                .Select(run => new McpSession(run.ClaudeSessionId, run.WorkstreamKey, run.TabTitle))
                .FirstOrDefault());

        _launcher.AllowedTools = TheseusMcp.AllowedToolsFor(tools.ToolNames);
        _mcp = new McpHttpServer(tools, TheseusMcp.DefaultPort);

        if (_mcp.Start() && _launcher is not null)
        {
            int port = _mcp.Port;
            _launcher.McpConfigFor = sessionId => TheseusMcp.ConfigJson(port, sessionId);
        }

        _refresh.Start(registry.Contributions<IRefreshParticipant>());
        shell.Refreshed += (_, _) => _refresh.BoardRefreshed();

        _watcher = new SessionRegistryWatcher(
            paths.SessionsDirectory,
            new SessionRegistryReader(paths.SessionsDirectory, new ProcessProbe()));

        _watcher.Changed += (_, _) => _refresh.RequestWithBoard("the sessions registry changed");
        _refresh.Request("startup");

        SessionJumpList.Show(this, sessions.Snapshot.Live);
        sessions.Refreshed += (_, _) => SessionJumpList.Show(this, sessions.Snapshot.Live);

        MainWindow = new MainWindow { DataContext = shell };
        desktop.Attach(MainWindow);
        MainWindow.Show();
    }

    /// <summary>
    /// Serves a taskbar menu request. Bringing a tab to the front is a window-manager operation, so
    /// this copy of Theseus can do it alone rather than finding the running one and asking it to.
    /// </summary>
    private static void Focus(TheseusPaths paths, string sessionId)
    {
        var registry = new SessionRegistryReader(paths.SessionsDirectory, new ProcessProbe());
        var session = registry.Read().WithSessionId(sessionId).FirstOrDefault();

        if (session is null)
        {
            TheseusLog.Warning("The taskbar asked for session {SessionId}, which is no longer running", sessionId);
            return;
        }

        var outcome = TerminalFocus.FocusSession(session.Pid, new ConsoleTitleReader().Read(session.Pid));

        TheseusLog.Information("The taskbar asked for session {SessionId}: {Outcome}", sessionId, outcome);
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        TheseusLog.Information("Theseus is closing");
        _usage?.Dispose();
        _resources?.Dispose();
        _attention?.Dispose();
        _watcher?.Dispose();

        // Blocked on, not awaited: the process ends when this method returns, and an awaited step
        // would let it end with an event source or a worker still running. Off the UI thread, so
        // nothing being stopped can wait on the thread that is waiting for it.
        if (!Task.Run(StopAsync).Wait(ExitLimit))
        {
            TheseusLog.Warning("Not everything had stopped {Limit} after the application closed; exiting anyway", ExitLimit);
        }

        base.OnExit(e);
        TheseusLog.Stop();
    }

    private async Task StopAsync()
    {
        if (_mcp is not null)
        {
            await _mcp.DisposeAsync().ConfigureAwait(false);
        }

        // The refresh pipeline first: after it, no refresh can reach a module that has been stopped.
        if (_refresh is not null)
        {
            await _refresh.DisposeAsync().ConfigureAwait(false);
        }

        await ModuleStops.StopAllAsync(_moduleStops, ModuleStops.DefaultLimit).ConfigureAwait(false);

        if (_launcher is not null)
        {
            await _launcher.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The version presented to the usage endpoint. It refuses requests that do not identify as
    /// Claude Code, so this is required rather than cosmetic.
    /// </summary>
    private const string ClaudeCodeVersion = "2.1.246";

    private static string LauncherPath(TheseusPaths paths) => LauncherKit.Prepare(
        Path.Combine(AppContext.BaseDirectory, "Theseus.Launcher.exe"),
        paths.LauncherDirectory);
}
