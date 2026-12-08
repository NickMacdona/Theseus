using System.IO;
using System.Windows;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Diagnostics;
using Theseus.Core.Launching;
using Theseus.Core.Messaging;
using Theseus.Core.Persistence;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;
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

        var shell = new ShellViewModel(board, sessions, settings, _launcher, plans, runs,
            new SessionTodoReader(paths.TasksDirectory), new TabColourAllocator(),
            new RunEndings(DateTimeOffset.UtcNow), paths);

        sink.StartLost = shell.Warn;

        if (ChildSessionCheck.Warning() is { } warning)
        {
            TheseusLog.Warning("{Warning}", warning);
            shell.Warn(warning);
        }
        shell.Refresh();
        shell.ApplyTheme();

        _watcher = new SessionRegistryWatcher(
            paths.SessionsDirectory,
            new SessionRegistryReader(paths.SessionsDirectory, new ProcessProbe()));

        _watcher.Changed += (_, _) => Dispatcher.BeginInvoke(shell.Refresh);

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

        // Sessions say what they are working on here; the time comes from the sampler above. The
        // session a request belongs to is found in the run log, off the UI thread, so a busy board
        // never keeps a session waiting on a tool call.
        var attention = new Theseus.Core.Attention.AttentionLog(paths.AttentionFile);

        _mcp = new McpHttpServer(
            new Theseus.Core.Mcp.McpHandler(
                Theseus.Core.Mcp.WorkTimeTools.Create(
                    new Theseus.Core.Attention.WorkLog(paths.WorkFile),
                    attention.Read,
                    () => DateTimeOffset.UtcNow),
                sessionId => runs.Read()
                    .Where(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(run => run.StartedUtc)
                    .Select(run => new Theseus.Core.Mcp.McpSession(run.ClaudeSessionId, run.WorkstreamKey, run.TabTitle))
                    .FirstOrDefault()),
            Theseus.Core.Mcp.TheseusMcp.DefaultPort);

        if (_mcp.Start() && _launcher is not null)
        {
            var port = _mcp.Port;
            _launcher.McpConfigFor = sessionId => Theseus.Core.Mcp.TheseusMcp.ConfigJson(port, sessionId);
        }

        SessionJumpList.Show(this, sessions.Snapshot.Live);
        sessions.Refreshed += (_, _) => SessionJumpList.Show(this, sessions.Snapshot.Live);

        MainWindow = new MainWindow { DataContext = shell };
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
    protected override async void OnExit(ExitEventArgs e)
    {
        TheseusLog.Information("Theseus is closing");
        _usage?.Dispose();
        _resources?.Dispose();
        _attention?.Dispose();

        if (_mcp is not null)
        {
            await _mcp.DisposeAsync();
        }
        _watcher?.Dispose();

        if (_launcher is not null)
        {
            await _launcher.DisposeAsync();
        }

        base.OnExit(e);
        TheseusLog.Stop();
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
