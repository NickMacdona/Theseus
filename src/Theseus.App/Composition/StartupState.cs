using System.IO;
using System.Windows;
using System.Windows.Threading;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Diagnostics;
using Theseus.Model.Persistence;
using Theseus.Model.Sessions;
using Theseus.Model.Settings;
using Theseus.Model.Updates;

namespace Theseus.App.Composition;

/// <summary>
/// What one start of Theseus shares between its modules: where its data is, the window thread, the start-up timer,
/// and what was started that must be stopped at exit, in the order <see cref="Stop"/> stops it.
/// </summary>
public sealed class StartupState
{
    /// <summary>The start-up timer's name for the whole start.</summary>
    public const string StartUp = "Start-up";

    private StartupSplash? _splash;

    /// <summary>Creates the context of one start.</summary>
    /// <param name="app">The running application, or null when only the object graph is built, as in a test.</param>
    /// <param name="dispatcher">The window thread.</param>
    /// <param name="dataDirectory">Where Theseus keeps its state.</param>
    /// <param name="folders">The other folders Theseus reads and writes.</param>
    /// <param name="steps">The start-up timer.</param>
    /// <param name="stepLog">Where the timer's steps are logged.</param>
    public StartupState(Application? app, Dispatcher dispatcher, string dataDirectory, ShellFolders folders, StepTimer steps, StepLog stepLog)
    {
        App = app;
        Dispatcher = dispatcher;
        DataDirectory = dataDirectory;
        Files = new DataFiles(dataDirectory);
        Folders = folders;
        Steps = steps;
        StepLog = stepLog;
    }

    /// <summary>Creates the context of the running application's start, timed into the log.</summary>
    public StartupState(Application app, string dataDirectory)
        : this(app, dataDirectory, new StepLog(TheseusLog.Debug, TheseusLog.Information))
    {
    }

    private StartupState(Application app, string dataDirectory, StepLog stepLog)
        : this(app, app.Dispatcher, dataDirectory, FoldersFor(dataDirectory), new StepTimer(TimeProvider.System, stepLog), stepLog)
    {
    }

    /// <summary>
    /// Starts the log and the start-up timer. A copy asked only to bring a tab to the front serves it, and a copy that
    /// finds another running gives way; both shut down, and are not <see cref="Running"/>.
    /// </summary>
    public void Begin(StartupEventArgs e)
    {
        Application app = App!;

        Directory.CreateDirectory(DataDirectory);
        TheseusLog.Start(Path.Combine(DataDirectory, "logs"));
        Steps.Begin(StartUp);

        if (FocusRequest.SessionIdIn(e.Args) is { } wanted)
        {
            Focus(wanted);
            app.Shutdown();
            return;
        }

        if (!SingleInstance.Claim())
        {
            app.Shutdown();

            return;
        }

        app.SessionEnding += (_, _) => Files.FlushDeferred();
        app.DispatcherUnhandledException += (_, args) =>
        {
            TheseusLog.Error(args.Exception, "An unhandled exception reached the dispatcher");
            args.Handled = false;
        };
        Running = true;
    }

    /// <summary>What start-up is doing, as the splash screen says it.</summary>
    public StartupProgress Progress { get; } = new(TimeProvider.System);

    /// <summary>Shows the splash screen, once this copy knows it is the one that starts; it stays until the board is first drawn.</summary>
    public void ShowSplash() => _splash = new StartupSplash(Progress);

    /// <summary>Says on the splash screen what start-up does next, and logs it.</summary>
    public void Doing(string what)
    {
        Progress.Doing(what);
        TheseusLog.Debug("Start-up: {Doing}", what);
    }

    /// <summary>Closes the splash screen, once the board is drawn or the start has failed.</summary>
    public void CloseSplash()
    {
        _splash?.Close();
        _splash = null;
    }

    /// <summary>Whether this copy goes on to build the board, rather than having served a taskbar request or given way.</summary>
    public bool Running { get; private set; }

    /// <summary>The running application, or null when only the object graph is built.</summary>
    public Application? App { get; }

    /// <summary>The window thread.</summary>
    public Dispatcher Dispatcher { get; }

    /// <summary>Where Theseus keeps the state the plan files have no room for.</summary>
    public string DataDirectory { get; }

    /// <summary>The files in the data folder, each claimed by the one store that keeps it.</summary>
    public DataFiles Files { get; }

    /// <summary>The other folders Theseus reads and writes.</summary>
    public ShellFolders Folders { get; }

    /// <summary>The start-up timer.</summary>
    public StepTimer Steps { get; }

    /// <summary>Where the timer's steps are logged.</summary>
    public StepLog StepLog { get; }

    /// <summary>The launcher copied into the data folder, which every tab runs.</summary>
    public string LauncherPath { get; set; } = string.Empty;

    /// <summary>What a restore asked for in Options said, or null when there was none.</summary>
    public string? Restored { get; set; }

    /// <summary>The settings as they were read before the board's migration ran.</summary>
    public TheseusSettings Current { get; set; } = TheseusSettings.Default;

    /// <summary>The main window, once it exists.</summary>
    public Window? MainWindow => App?.MainWindow;

    /// <summary>The window a dialog is asked from, which owns it (baseline W8, A6); the main window when none is active.</summary>
    public Window? ActiveWindow => App?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? MainWindow;

    /// <summary>The data snapshots, taken before any store opens.</summary>
    public DataSnapshots? Snapshots { get; set; }

    /// <summary>Starts tabs and headless runs.</summary>
    public LaunchCoordinator? Launcher { get; set; }

    /// <summary>Watches Claude Code's session registry.</summary>
    public SessionRegistryWatcher? Watcher { get; set; }

    /// <summary>The usage panel, which polls.</summary>
    public UsageViewModel? Usage { get; set; }

    /// <summary>The resources panel, which samples.</summary>
    public ResourcesViewModel? Resources { get; set; }

    /// <summary>The time sampler.</summary>
    public AttentionSampler? Attention { get; set; }

    /// <summary>The release feed the update check reads.</summary>
    public GitHubReleaseFeed? Releases { get; set; }

    /// <summary>The GitHub client for pull request and CI status.</summary>
    public Theseus.Model.CiStatus.GitHubStatusClient? GitHubStatus { get; set; }

    /// <summary>Pull request and CI status on cards.</summary>
    public CiStatusViewModel? CiStatus { get; set; }

    /// <summary>The update check's timer.</summary>
    public DispatcherTimer? UpdateTimer { get; set; }

    /// <summary>The local MCP and lock server.</summary>
    public McpHttpServer? Mcp { get; set; }

    /// <summary>The lock sweep's timer.</summary>
    public Timer? LockSweep { get; set; }

    /// <summary>The timer that stops starts of work nobody stopped.</summary>
    public Timer? StaleStarts { get; set; }

    /// <summary>The lock strip.</summary>
    public LocksViewModel? Locks { get; set; }

    /// <summary>What runs once the board is first interactive, in the order added: work that must not hold up the window.</summary>
    public List<Action> WhenInteractive { get; } = [];

    /// <summary>The UI stall heartbeat, once the board is interactive.</summary>
    public UiLagHeartbeat? Heartbeat { get; set; }

    /// <summary>The heartbeat's timer.</summary>
    public DispatcherTimer? HeartbeatTimer { get; set; }

    /// <summary>Asks a yes-or-no question owned by the active window.</summary>
    public bool Confirm(string title, string question, string action) =>
        new QuestionWindow(title, question, action) { Owner = ActiveWindow }.Ask() == true;

    /// <summary>Restarts Theseus, so every store is read again; says why not when the helper could not start.</summary>
    public void Restart(ShellViewModel shell)
    {
        if (new TheseusRestart().Start(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Theseus.exe"),
                Environment.ProcessId) is { } notStarted)
        {
            shell.Warn(notStarted);

            return;
        }

        MainWindow?.Close();
    }

    /// <summary>The heartbeat hears the machine wake, so a sleep is not counted as a stall.</summary>
    public void PowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs args)
    {
        if (args.Mode == Microsoft.Win32.PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() => Heartbeat?.Resume());
        }
    }

    /// <summary>Logs what start-up did.</summary>
    public void Information(string template, params object?[] values) => TheseusLog.Information(template, values);

    /// <summary>Logs what start-up found wrong but could carry on past.</summary>
    public void Warning(string template, params object?[] values) => TheseusLog.Warning(template, values);

    /// <summary>Logs what start-up found wrong but could carry on past, with the exception that said so.</summary>
    public void Warning(Exception exception, string template, params object?[] values) => TheseusLog.Warning(exception, template, values);

    /// <summary>Flushes and closes the log, last of all at exit.</summary>
    public void EndLog() => TheseusLog.Stop();

    /// <summary>
    /// Stops what was started, in the order it has always been stopped, before returning: <c>OnExit</c> was
    /// <c>async void</c>, so the process could end at its first await with the pipe and the server still open (VSC-08).
    /// Each asynchronous disposal runs off the window thread, which is blocked here, and is given a few seconds.
    /// </summary>
    public void Stop()
    {
        Files.FlushDeferred();
        TheseusLog.Information("Theseus is closing");
        HeartbeatTimer?.Stop();
        Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerModeChanged;

        if (Heartbeat is not null)
        {
            TheseusLog.Information("The longest UI stall this run was {Milliseconds:0} ms", Heartbeat.Longest.TotalMilliseconds);
        }

        if (Theseus.Model.Status.TheseusStatusFile.Read() is { } status && status.ProcessId == Environment.ProcessId)
        {
            Theseus.Model.Status.TheseusStatusFile.Write(status with { StoppedUtc = DateTimeOffset.UtcNow });
        }
        Usage?.Dispose();
        Resources?.Dispose();
        Attention?.Dispose();
        UpdateTimer?.Stop();
        Releases?.Dispose();
        CiStatus?.Dispose();
        GitHubStatus?.Dispose();

        Locks?.Dispose();

        DisposeOffThread(StaleStarts);
        DisposeOffThread(LockSweep);
        DisposeOffThread(Mcp);
        Watcher?.Dispose();
        DisposeOffThread(Launcher);
    }

    private static void DisposeOffThread(IAsyncDisposable? disposable)
    {
        if (disposable is not null && !Task.Run(() => disposable.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(5)))
        {
            TheseusLog.Warning("{Type} did not finish closing within five seconds", disposable.GetType().Name);
        }
    }

    /// <summary>The folders a start uses for this user, beyond the data folder.</summary>
    private static ShellFolders FoldersFor(string dataDirectory) => new(
        dataDirectory,
        AppContext.BaseDirectory,
        Theseus.Model.Guards.GuardInstallation.UserConfigFolder(),
        Theseus.Model.Trust.ClaudeFolderTrust.UserConfigPath(),
        Theseus.Model.Stopping.StopRequestRoot.Default,
        Theseus.Model.Stopping.StopRequestRoot.Tells,
        Theseus.Model.Questions.OwnerQuestionRoot.Default,
        Theseus.Model.Questions.PermissionPromptStore.DefaultRoot,
        Theseus.Model.Sessions.WorkflowRunReader.DefaultDirectory,
        Theseus.Model.Links.HoldoutLocation.DefaultRoot(),
        Theseus.Model.Stopping.HookInstallation.SettingsPath);

    /// <summary>
    /// Serves a taskbar menu request. Bringing a tab to the front is a window-manager operation, so
    /// this copy of Theseus can do it alone rather than finding the running one and asking it to.
    /// </summary>
    private static void Focus(string sessionId)
    {
        SessionRegistryReader registry = new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe());
        LiveSession? session = registry.Read().WithSessionId(sessionId).FirstOrDefault();

        if (session is null)
        {
            TheseusLog.Warning("The taskbar asked for session {SessionId}, which is no longer running", sessionId);
            return;
        }

        FocusOutcome outcome = TerminalFocus.FocusSession(session.Pid, new ConsoleTitleReader().Read(session.Pid));

        TheseusLog.Information("The taskbar asked for session {SessionId}: {Outcome}", sessionId, outcome);
    }
}
