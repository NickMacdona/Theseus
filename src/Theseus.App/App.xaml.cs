using System.IO;
using System.Windows;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Colour;
using Theseus.Model.Domain;
using Theseus.Model.Diagnostics;
using Theseus.Model.Launching;
using Theseus.Model.Guards;
using Theseus.Model.Links;
using Theseus.Model.Locks;
using Theseus.Model.Messaging;
using Theseus.Model.Persistence;
using Theseus.Model.Sessions;
using Theseus.Model.Settings;
using Theseus.Model.Usage;
using Theseus.Model.Terminal;
using Theseus.Model.Updates;

namespace Theseus.App;

/// <summary>Composition root. Everything the window needs is built here and nowhere else.</summary>
public partial class App : Application
{
    private LaunchCoordinator? _launcher;
    private SessionRegistryWatcher? _watcher;
    private UsageViewModel? _usage;
    private ResourcesViewModel? _resources;
    private AttentionSampler? _attention;
    private GitHubReleaseFeed? _releases;
    private Theseus.Model.CiStatus.GitHubStatusClient? _gitHubStatus;
    private CiStatusViewModel? _ciStatus;
    private System.Windows.Threading.DispatcherTimer? _updateTimer;
    private McpHttpServer? _mcp;
    private Timer? _lockSweep;
    private Timer? _staleStarts;
    private LocksViewModel? _locks;
    private const string StartUp = "Start-up";

    private UiLagHeartbeat? _heartbeat;
    private System.Windows.Threading.DispatcherTimer? _heartbeatTimer;
    private DataSnapshots? _snapshots;

    /// <summary>Where Theseus keeps the state the plan files have no room for.</summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Theseus");

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Directory.CreateDirectory(DataDirectory);
        TheseusLog.Start(Path.Combine(DataDirectory, "logs"));

        StepLog stepLog = new(TheseusLog.Debug, TheseusLog.Information);
        StepTimer steps = new(TimeProvider.System, stepLog);
        steps.Begin(StartUp);

        if (FocusRequest.SessionIdIn(e.Args) is { } wanted)
        {
            Focus(wanted);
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

        // Before any store opens or anything is written: a restore asked for in Options, then the start-up snapshot.
        _snapshots = new DataSnapshots(DataDirectory);
        string? restored = _snapshots.ApplyPendingRestore();
        _snapshots.Take("start-up");
        steps.Mark("snapshot", StartUp);
        StoreHealth storeHealth = new();

        var launcherPath = LauncherPath;
        LauncherClearUp.Run(Path.Combine(DataDirectory, "launcher"), launcherPath, DateTimeOffset.UtcNow);
        steps.Mark("launcher clear-up", StartUp);

        var settings = new SettingsStore(Path.Combine(DataDirectory, "settings.json"), storeHealth);
        var current = settings.Read();

        Directory.CreateDirectory(current.PlanDirectory);

        var plans = new PlanStore(current.PlanDirectory);
        var boardStore = new BoardStore(Path.Combine(DataDirectory, "board.json"), storeHealth);

        // Before the board is built, not after: it reads the settings this may rewrite.
        BoardMigration.Run(settings, boardStore, plans);
        BoardMigration.Tidy(settings, boardStore);
        steps.Mark("settings and migration", StartUp);

        var board = new BoardViewModel(plans, boardStore, settings);
        var sessions = new SessionsViewModel(
            new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()),
            new ConsoleTitleReader());

        var runs = new RunLog(Path.Combine(DataDirectory, "runs.jsonl"));
        var sink = new BoardLaunchEventSink(board, Dispatcher, runs);

        _launcher = new LaunchCoordinator(
            sink,
            new CachedTerminalResolver(new TerminalResolver(current.TerminalExecutablePath), new SystemClock()),
            new ClaudeLocator(current.ClaudeExecutablePath),
            new SessionIdFactory(),
            runs,
            new SystemClock(),
            ShimProtocol.DefaultPipeName,
            launcherPath,
            settings,
            new ProcessLauncher(),
            sink.Expect);

        ShellFolders folders = new(
            DataDirectory,
            AppContext.BaseDirectory,
            Theseus.Model.Guards.GuardInstallation.UserConfigFolder(),
            Theseus.Model.Trust.ClaudeFolderTrust.UserConfigPath(),
            Theseus.Model.Stopping.StopRequestRoot.Default,
            Theseus.Model.Stopping.StopRequestRoot.Tells,
            Theseus.Model.Questions.OwnerQuestionRoot.Default,
            Theseus.Model.Questions.PermissionPromptStore.DefaultRoot,
            WorkflowRunReader.DefaultDirectory,
            Theseus.Model.Links.HoldoutLocation.DefaultRoot(),
            Theseus.Model.Stopping.HookInstallation.SettingsPath);
        SystemClock shellClock = new();
        var shell = new ShellViewModel(board, sessions, settings, _launcher, plans, runs,
            new SessionTodoReader(SessionTodoReader.DefaultDirectory), new TabColourAllocator(),
            new RunEndings(DateTimeOffset.UtcNow),
            folders, new ShellStores(folders, shellClock, storeHealth), shellClock,
            new Theseus.App.Platform.Dispatching.WpfUiDispatcher(Dispatcher))
        {
            Steps = steps,
        };
        steps.Mark("shell built", StartUp);

        // Sessions report on links from the MCP server's threads, so a change made off the UI thread
        // redraws the board. The board's own changes already refresh it.
        var links = new LinkBook(new LinkStateStore(Path.Combine(DataDirectory, "links.json"), storeHealth), new SystemClock())
        {
            CurrentPieceOf = shell.CurrentPieceOf,
        };
        var snapshots = new BoardSnapshotSource();
        var chains = new ChainsViewModel(
            links,
            () => [.. shell.Board.Cards],
            () => settings.Read().BriefFolderName,
            shell.Refresh,
            key => shell.ShowCardLinksCommand.Execute(shell.Board.Card(key)));

        shell.Chains = chains;
        StoreHealthViewModel storeNotice = new(storeHealth, action => Dispatcher.BeginInvoke(action), Confirm, () => Restart(shell), shell.Warn);
        shell.Settings.Snapshots = new SnapshotsViewModel(_snapshots, Confirm, () => Restart(shell));

        if (restored is not null)
        {
            shell.Warn(restored);
        }

        shell.Snapshots = snapshots;
        chains.ReportArrived = shell.Say;
        chains.FocusCard = key => shell.FocusCardCommand.Execute(shell.Board.Card(key));
        chains.ReportConfirmed = shell.ReportConfirmed;
        chains.ProjectTitle = shell.ProjectTitle;
        chains.StartAsked = key => shell.StartRequests.Pending.Any(request => string.Equals(request.CardKey, key, StringComparison.OrdinalIgnoreCase));
        chains.Settings = settings;

        var workItems = new WorkItemBook(Path.Combine(DataDirectory, "work-items.json"), storeHealth);
        shell.WorkItems = workItems;
        workItems.Changed += (_, _) => Dispatcher.BeginInvoke(shell.SyncPullRequests);
        var proposals = new Theseus.Model.Proposals.ProposalBook(
            new Theseus.Model.Proposals.ProposalStateStore(Path.Combine(DataDirectory, "proposals.json"), storeHealth), new SystemClock());
        var proposed = new ProposalsViewModel(proposals, () => [.. shell.Board.Cards], shell.ReviewProposal)
        {
            Arrived = shell.Say,
            Rejected = shell.ProposalRejected,
            ShowBrief = brief => new RecordsWindow(new RecordsViewModel($"Brief: {Path.GetFileName(Path.GetDirectoryName(brief))}",
                new Theseus.Model.Projects.RecordEntry("Brief", "What the proposing session asks the new workstream to do",
                    Theseus.Model.Projects.StageNodeState.Done, brief) { StateText = "written" },
                path => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })))
            {
                Owner = MainWindow,
            }.Show(),
        };

        chains.Proposals = proposed;
        proposals.Changed += (_, _) => Dispatcher.BeginInvoke(proposed.Update);
        sink.StartLost = shell.StartLost;
        shell.RunsChecksItself = true;
        shell.AskChecklist = model =>
            new ChecklistWindow(model) { Owner = Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? MainWindow }
                .ShowDialog() == true ? model.Ticked : null;
        sink.InFlight = _launcher.InFlight;
        links.Changed += (_, _) =>
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(shell.Refresh);
            }
        };
        _launcher.RelatedFor = chains.RelatedParagraph;
        _launcher.RelatedSince = chains.RelatedSince;
        _launcher.TrustFolders = folders => shell.Settings.FolderTrust?.KeepLaunch(folders);

        if (ChildSessionCheck.Warning() is { } warning)
        {
            TheseusLog.Warning("{Warning}", warning);
            shell.Warn(warning);
        }

        foreach (var guard in shell.Settings.Guards)
        {
            // Owned by the active window: both are asked from Options, and one owned by the main window sat behind it (A6).
            guard.ConfirmChange = change =>
                new QuestionWindow($"Add the {guard.Name}'s hook entry?", change, "_Add hook entry") { Owner = ActiveWindow }.Ask() == true;
        }

        if (shell.Settings.AutoMode is { } autoMode)
        {
            autoMode.ConfirmChange = change =>
                new QuestionWindow("Write auto mode's environment?", change, "_Write environment") { Owner = ActiveWindow }.Ask() == true;
        }

        // The stop hook is written only after the owner reads the exact entry and agrees (first-run-setup brief step 1).
        shell.FirstRun.ConfirmChange = change =>
            new QuestionWindow("Add the stop hook to Claude Code's settings?", change, "_Add hook entry") { Owner = ActiveWindow }.Ask() == true;
        shell.FirstRun.ShowWindow = () =>
            new FirstRunWindow { Owner = ActiveWindow, DataContext = shell.FirstRun }.ShowDialog();

        if (shell.Settings.FolderTrust is { } trust)
        {
            trust.ChooseFolder = () =>
            {
                var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a base folder to keep trusted" };

                return dialog.ShowDialog(ActiveWindow) == true ? dialog.FolderName : null;
            };

            // An install that had a projects or worktrees folder gets the base folders' defaults once, and is told (1.3f).
            var upgraded = trust.SetDefaultsOnUpgrade();
            var kept = trust.Keep();

            if (upgraded)
            {
                shell.Warn($"Theseus now keeps your base folders trusted in Claude Code, so sessions under them are not asked: {trust.Folders.Replace(Environment.NewLine, ", ")}. To take that back, Options › Folders › Undo.");
            }
            else if (kept.Failure is { } failure)
            {
                shell.Warn($"Folder trust: {failure}");
            }
        }

        // Said once for each set of guards to set up, and again when it changes, such as an update bringing a newer guard.
        if (GuardNotice(settings) is { } guardNotice)
        {
            TheseusLog.Warning("{Warning}", guardNotice);
            shell.Warn(guardNotice);
        }
        steps.Mark("services wired", StartUp);
        shell.Refresh();
        proposed.Update();
        shell.ApplyTheme();

        _watcher = new SessionRegistryWatcher(
            SessionRegistryReader.DefaultDirectory,
            new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()));

        _watcher.Changed += (_, _) => Dispatcher.BeginInvoke(shell.Refresh);

        _usage = new UsageViewModel(
            new OAuthUsageClient(new CredentialFileSource(), new SystemClock(), ClaudeCodeVersion),
            new UsagePollSchedule(new SystemClock()),
            new SystemClock());

        shell.Usage = _usage;

        _resources = new ResourcesViewModel(
            () => [.. shell.Board.Cards],
            sessionId => shell.Sessions.Find(sessionId)?.Pid,
            current.CoreClamp);
        shell.Resources = _resources;

        // Sessions say what they are working on here; the time comes from the sampler above. The
        // session a request belongs to is found in the run log, off the UI thread, so a busy board
        // never keeps a session waiting on a tool call.
        var attention = new Theseus.Model.Attention.AttentionLog(Path.Combine(DataDirectory, "attention.jsonl"));

        var clock = new SystemClock();
        var testContainers = new DockerTestContainers();
        var lockHistory = new LockHistory(Path.Combine(DataDirectory, "locks-history.jsonl"));
        var locks = new LockBook(
            new LockStateStore(Path.Combine(DataDirectory, "locks.json"), storeHealth),
            lockHistory,
            new RegistryLockLiveness(new ProcessProbe(), new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()), clock),
            clock,
            new WindowsProcessTree(new ProcessProbe()),
            OrphanCleaner.ForThisMachine(new ProcessProbe(), testContainers),
            cardFamily: card => Theseus.Model.Links.RunFamily.Of(card, snapshots.Current, links.Active),
            tableStore: new ResourceTableStore(Path.Combine(DataDirectory, "resources.json"), storeHealth));

        _lockSweep = new Timer(_ => locks.Sweep(), null, TimeSpan.Zero, TimeSpan.FromSeconds(15));
        _locks = new LocksViewModel(locks, () => DateTimeOffset.UtcNow, ticket => LockColours.For(ticket, shell.Board.Cards), testContainers,
            (ticket, now) => LockIdle.For(ticket, shell.Board.Cards, now)) { Settings = settings };
        shell.Locks = _locks;
        shell.LockBook = locks;

        // Locks and Chains share the right-hand side and never sit side by side: with the sessions
        // panel open as well, two would leave the board one column wide.
        _locks.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(LocksViewModel.IsOpen) && _locks.IsOpen)
            {
                chains.IsOpen = false;
            }
        };
        chains.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ChainsViewModel.IsOpen) && chains.IsOpen)
            {
                _locks.IsOpen = false;
            }
        };

        var stageReports = new Theseus.Model.Projects.StageReportBook(Path.Combine(DataDirectory, "stage-skips.json"), storeHealth);
        shell.StageReports = stageReports.Reports;
        stageReports.Changed += (_, _) => Dispatcher.BeginInvoke(shell.Refresh);

        // 7.3: every card's time goes to the piece it was spent on. A card's piece is found from the board as it stands;
        // what the owner and sessions do to a piece is kept with its time and who did it.
        string? PieceOf(string cardKey) => snapshots.Current.Card(cardKey)?.Workstream is { } card
            ? shell.PieceIds.IdOf(card, shell.MemberOf, links.Active)
            : null;

        var pieceEvents = new Theseus.Model.Projects.PieceEvents(
            new Theseus.Model.Persistence.JsonLinesFile<Theseus.Model.Projects.PieceEvent>(Path.Combine(DataDirectory, "piece-events.jsonl")),
            shell.PieceIds, shell.MemberOf, PieceOf, () => DateTimeOffset.UtcNow);
        shell.PieceEvents = pieceEvents;

        if (_launcher is not null)
        {
            _launcher.LaunchedCard = stageReports.Forget;
        }

        // Duties are kept here, so they survive a restart of Theseus or of the machine.
        var duties = new Theseus.Model.Duties.DutyBook(
            new Theseus.Model.Duties.DutyStore(Path.Combine(DataDirectory, "duties.json"), storeHealth), clock);
        shell.Duties = duties;
        shell.ShowDutiesWindow = model =>
            new DutiesWindow(model) { Owner = Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? MainWindow }.ShowDialog();
        shell.AskDuty = model =>
            new DutyEditWindow(model) { Owner = Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? MainWindow }.ShowDialog() == true;
        shell.ConfirmDutyDelete = text =>
            new QuestionWindow("Delete duties?", text, "_Delete") { Owner = ActiveWindow }.Ask() == true;

        var workLog = new Theseus.Model.Attention.WorkLog(Path.Combine(DataDirectory, "work.jsonl"));
        shell.UseStandupRecords(links, workLog);
        var ledger = new Theseus.Model.Running.RunLedger(Path.Combine(DataDirectory, "run-ledger.jsonl"));

        // Machine time as reported: the sampled intervals with the ledger's headless runs merged in, overlaps removed (7.3).
        IReadOnlyList<Theseus.Model.Attention.AttentionInterval> MeasuredTime() =>
            Theseus.Model.Attention.MachineTime.Merge(attention.Read(), ledger.Read());

        Theseus.Model.Mcp.McpSession? LaunchedSession(string sessionId) => runs.Read()
            .Where(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(run => run.StartedUtc)
            .Select(run => new Theseus.Model.Mcp.McpSession(run.ClaudeSessionId, run.WorkstreamKey, run.TabTitle))
            .FirstOrDefault();

        var mcpHandler = new Theseus.Model.Mcp.McpHandler(
                workLog,
                MeasuredTime,
                LaunchedSession,
                () => DateTimeOffset.UtcNow,
                locks: locks,
                links: links,
                board: () => snapshots.Current,
                paths: new SessionPathRule(current.PlanDirectory, DataDirectory),
                proposals: proposals,
                briefFolderName: () => settings.Read().BriefFolderName,
                approve: (proposal, startNow) => Dispatcher.Invoke(() => shell.ApproveFromSession(proposal, startNow)),
                workItems: workItems,
                control: new DispatchedWorkstreamControl(shell.WorkstreamControl, Dispatcher),
                gates: new DispatchedSpecGates(shell.SpecGatesOnBoard, Dispatcher),
                // Read off the UI thread: the log has its own lock, and a board busy with a dialog must not lose what it marks
                // read (review of PR 6, finding 2).
                events: shell.EventsFor,
                projectTools: new Theseus.Model.Mcp.ProjectTools(shell.MemberOf, shell.ProjectReadingOf, stageReports,
                    () => DateTimeOffset.UtcNow, write: (project, edit) => Dispatcher.Invoke(() => shell.WriteProjectFile(project, edit)),
                    pieceEvents: pieceEvents),
                create: (proposal, startNow) => Dispatcher.Invoke(() => shell.CreateForSession(proposal, startNow)),
                askOwner: new Theseus.Model.Mcp.AskOwnerTool(shell.Questions, () => DateTimeOffset.UtcNow,
                    () => Dispatcher.BeginInvoke(shell.Refresh)),
                startRequests: shell.StartRequests,
                duties: new Theseus.Model.Mcp.DutyTools(duties, record: (card, text) =>
                    Dispatcher.BeginInvoke(() => shell.RecordDutyEvent(card, text))),
                arbiter: () => settings.Read().LockArbiterCard);

        // From the owner's setting only (2.4 W2): the card a session runs for, and that card's project, as the board has them.
        mcpHandler.IsUnattended = sessionId => _launcher?.LaunchedUnattended(sessionId) == true || runs.Read()
            .Where(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(run => run.StartedUtc)
            .Select(run => snapshots.Current.Card(run.WorkstreamKey)?.Workstream.Project)
            .FirstOrDefault() is { } project
            && Theseus.Model.Projects.UnattendedProjects.IsOn(project, settings.Read().UnattendedProjects);

        mcpHandler.PieceEvents = pieceEvents;

        mcpHandler.ProposalProjectOf = project => shell.ProjectReadingOf(project)?.Folder is { } home
            ? new Theseus.Model.Proposals.ProposalProject(Path.Combine(home, "work"),
                Theseus.Model.Projects.ProjectBranchRules.GrantedPrimary(project, settings.Read().ProjectBranchRules,
                    name => shell.ProjectReadingOf(name)?.File?.PrimaryBranch))
            : null;

        WireHeadless(shell, settings, mcpHandler);

        WireTimeRecording(shell, runs, attention, stageReports, pieceEvents, PieceOf, mcpHandler, workLog, lockHistory, MeasuredTime);

        // 7.4: the Time window reads every time record, read only, on each refresh. Nothing is written back.
        var gaps = new Theseus.Model.Persistence.JsonLinesFile<Theseus.Model.Attention.AttentionGap>(Path.Combine(DataDirectory, "attention-gaps.jsonl"));
        var methods = new Theseus.Model.Persistence.JsonLinesFile<Theseus.Model.Attention.MethodBreak>(Path.Combine(DataDirectory, "attention-methods.jsonl"));
        shell.TimeSource = range =>
        {
            IReadOnlyList<Workstream> cards = [.. shell.Board.Cards.Select(card => card.Workstream), .. shell.Board.ArchivedWorkstreams];
            var now = DateTimeOffset.Now;

            return new Theseus.Model.Reporting.Time.TimeData(
                Theseus.Model.Reporting.Time.TimeFactBuilder.Build(
                    MeasuredTime(), workLog.Read(), Theseus.Model.Attention.LockWaits.From(lockHistory.Read(), cards), cards, shell.MemberOf,
                    TimeZoneInfo.Local, now),
                Theseus.Model.Reporting.Time.RunFactBuilder.Build(ledger.Read(), cards, TimeZoneInfo.Local),
                Theseus.Model.Reporting.Time.OpenTimeBuilder.For(range.First, range.Last, runs.Read(), cards,
                    sessionId => shell.Sessions.Snapshot.WithSessionId(sessionId).Count > 0, now),
                gaps.Read(),
                methods.Read());
        };

        _mcp = new McpHttpServer(
            mcpHandler,
            Theseus.Model.Mcp.TheseusMcp.DefaultPort,
            new Theseus.Model.Mcp.LocalRequestGate(),
            new LockHttpApi(locks, () => DateTimeOffset.UtcNow));

        if (_mcp.Start() && _launcher is not null)
        {
            var port = _mcp.Port;
            _launcher.McpConfigFor = sessionId => Theseus.Model.Mcp.TheseusMcp.ConfigJson(port, sessionId);

            // Sessions learn from a file, not an event, that Theseus has stopped or restarted: once it
            // has gone it can tell them nothing (Nigel, 2026-10-30).
            var hook = Path.Combine(AppContext.BaseDirectory, "Theseus.Hook.exe");
            _launcher.SessionSettings = File.Exists(hook) ? Theseus.Model.Status.TheseusHookSettings.Json(hook) : null;
            _launcher.UnattendedSessionSettings = File.Exists(hook) ? Theseus.Model.Status.TheseusHookSettings.Json(hook, unattended: true) : null;
            _launcher.Launched = sessionId => new Theseus.Model.Status.StatusSeenStore().Write(sessionId,
                Theseus.Model.Status.TheseusStatusNotice.Marker(Theseus.Model.Status.TheseusStatusFile.Read(),
                    Theseus.Model.Status.TheseusStatusFile.IsRunning));
            Theseus.Model.Status.TheseusStatusFile.Write(new Theseus.Model.Status.TheseusStatus(
                Environment.ProcessId, DateTimeOffset.UtcNow, null, AppVersion.Current));
        }

        SessionJumpList.Show(this, sessions.Snapshot.Live);
        sessions.Refreshed += (_, _) => SessionJumpList.Show(this, sessions.Snapshot.Live);

        StartUpdateChecks(shell, settings);

        // Pull request and CI status on cards, read from GitHub with no token (pr-ci-status). The first poll waits for the
        // timer's first tick, a minute in, as the update check does, so the board is up first.
        _gitHubStatus = new Theseus.Model.CiStatus.GitHubStatusClient(AppVersion.Current);
        _ciStatus = new CiStatusViewModel(_gitHubStatus);
        shell.CiStatus = _ciStatus;
        shell.SyncPullRequests();

        MainWindow = new MainWindow { DataContext = shell };
        ((MainWindow)MainWindow).StoreHealthBar.DataContext = storeNotice;
        // The buttons say what they do (baseline A3, W17): Start only the others only when there are others; Cancel starts nothing.
        shell.ConfirmFlaggedStart = (question, hasOthers) =>
            new QuestionWindow("Start paused or blocked work?", question, "_Clear marks and start",
                hasOthers ? "_Start only the others" : null) { Owner = ActiveWindow }.Ask();
        // Close and Archive ask once, naming what runs and what stops (archive-a-project); Cancel closes nothing (A3).
        shell.ConfirmProjectClose = (caption, question, action) =>
            new QuestionWindow(caption, question, action) { Owner = ActiveWindow }.Ask() == true;
        shell.ConfirmProjectCard = (question, action) =>
            new QuestionWindow($"{action} a card of a running project?", question, $"_{action}") { Owner = ActiveWindow }.Ask() == true;
        // Owned by the active window, or the board when none is: Options closes itself before Project properties opens (W8).
        shell.AskProjectProperties = properties =>
            new ProjectPropertiesWindow(properties) { Owner = ActiveWindow }.ShowDialog() == true;
        // Owned by the window it was asked from, so a spec window is blocked behind its question (review of PR 5, 13).
        shell.ConfirmAcceptSpec = question =>
            new QuestionWindow("Accept spec?", question, "_Accept spec") { Owner = ActiveWindow }.Ask() == true;
        // Stays modal (Nigel, 2026-11-23): a refusal only in the status line read as "nothing happens".
        shell.ExplainRefusal = (title, text) =>
        {
            QuestionWindow box = QuestionWindow.Information(title, text);
            box.Owner = ActiveWindow;
            box.ShowDialog();
        };
        // A start a breaker refused offers the reset where Start was pressed (Nigel, 2026-11-25); Cancel starts nothing.
        shell.AskRefusedStart = (title, text, action) =>
            new QuestionWindow(title, text, action) { Owner = ActiveWindow }.Ask() == true;
        // Decide later is Cancel, so Esc chooses it; "(Esc)" is not part of its label (A3).
        shell.AskStartRequest = (title, question) =>
            new QuestionWindow(title, question, "_Allow and start", "_Refuse", "Decide later") { Owner = ActiveWindow }.Ask();
        shell.StartRequests.Changed += (_, _) => Dispatcher.BeginInvoke(shell.Refresh);
        shell.AskNewProject = (name, title) =>
        {
            var window = new NewProjectWindow(name, title) { Owner = MainWindow };

            return window.ShowDialog() == true ? window.Details : null;
        };
        // A question asked with ask_owner is answered here (2.4e); Cancel answers nothing.
        shell.AskAnswer = model => new AnswerQuestionWindow(model) { Owner = ActiveWindow }.ShowDialog() == true ? model : null;
        shell.AskText = (title, label, initial) =>
        {
            return new TextPromptWindow(title, label, initial) { Owner = ActiveWindow }.Ask();
        };
        shell.ShowRecordsWindow = model => new RecordsWindow(model) { Owner = MainWindow }.Show();
        shell.ShowProposalWindow = model => new ProposalWindow(model) { Owner = MainWindow }.Show();
        var specWindows = new Dictionary<string, SpecWindow>(StringComparer.OrdinalIgnoreCase);
        shell.ShowSpec = model =>
        {
            var key = $"{model.Shown.Project}/{model.Shown.Slug}";

            if (specWindows.TryGetValue(key, out var open))
            {
                open.Activate();

                return;
            }

            var window = new SpecWindow(model, shell.SettingsStore.Read().SpecWindow,
                placement => shell.SettingsStore.Write(shell.SettingsStore.Read() with { SpecWindow = placement }))
            {
                Owner = MainWindow,
            };
            window.Closed += (_, _) => specWindows.Remove(key);
            specWindows[key] = window;
            window.Show();
        };
        shell.AskObjective = () =>
        {
            var window = new AddObjectiveWindow { Owner = MainWindow };

            return window.ShowDialog() == true ? window.Objective : null;
        };
        shell.AskAddToProject = (projects, slug, chosen) =>
        {
            var window = new AddToProjectWindow(projects, slug, chosen) { Owner = MainWindow };

            return window.ShowDialog() == true ? window.Choice : null;
        };
        steps.Mark("services started", StartUp);
        TimeColdStart(steps, stepLog);
        MainWindow.Show();
        steps.Mark("window shown", StartUp);

        // A board with no projects folder is set up before anything is greyed out (Nigel, 2026-11-25); once the board is drawn.
        if (Theseus.Model.Setup.FirstRunSetup.ShowsAtStartup(settings.Read()))
        {
            Dispatcher.BeginInvoke(shell.FirstRun.Open, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    /// <summary>
    /// Marks the board visible when the window first renders and interactive when the dispatcher first goes idle, logs
    /// both from the process start, then starts the heartbeat (Nigel, 2026-12-01).
    /// </summary>
    private void TimeColdStart(StepTimer steps, StepLog stepLog)
    {
        DateTime processStart = System.Diagnostics.Process.GetCurrentProcess().StartTime;
        double visible = 0;

        MainWindow.ContentRendered += Rendered;

        void Rendered(object? sender, EventArgs args)
        {
            MainWindow.ContentRendered -= Rendered;
            visible = (DateTime.Now - processStart).TotalMilliseconds;
            steps.Mark("board visible", StartUp);
            Dispatcher.BeginInvoke(Interactive, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        void Interactive()
        {
            steps.Mark("interactive", StartUp);
            steps.End(StartUp);
            TheseusLog.Information("Cold start: the board was visible {Visible:0} ms and interactive {Interactive:0} ms after the process started",
                visible, (DateTime.Now - processStart).TotalMilliseconds);

            TimeSpan interval = TimeSpan.FromMilliseconds(100);
            _heartbeat = new UiLagHeartbeat(TimeProvider.System, steps, stepLog, interval, TimeSpan.FromMilliseconds(100));
            _heartbeatTimer = new System.Windows.Threading.DispatcherTimer(interval, System.Windows.Threading.DispatcherPriority.Normal,
                (_, _) => _heartbeat.Tick(), Dispatcher);
            Microsoft.Win32.SystemEvents.PowerModeChanged += PowerModeChanged;
        }
    }

    private void PowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs args)
    {
        if (args.Mode == Microsoft.Win32.PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() => _heartbeat?.Resume());
        }
    }

    private bool Confirm(string title, string question, string action) =>
        new QuestionWindow(title, question, action) { Owner = ActiveWindow }.Ask() == true;

    /// <summary>Restarts Theseus, so every store is read again; says why not when the helper could not start.</summary>
    private void Restart(ShellViewModel shell)
    {
        if (new TheseusRestart().Start(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Theseus.exe"),
                Environment.ProcessId) is { } notStarted)
        {
            shell.Warn(notStarted);

            return;
        }

        MainWindow?.Close();
    }

    /// <summary>The window a dialog is asked from, which owns it (baseline W8, A6); the main window when none is active.</summary>
    private Window? ActiveWindow => Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? MainWindow;

    /// <summary>
    /// Checks the public releases a minute after starting, so the board is up first, and every six
    /// hours after that. GitHub allows sixty unauthenticated calls an hour; this makes four a day.
    /// </summary>
    private void StartUpdateChecks(ShellViewModel shell, SettingsStore settings)
    {
        _releases = new GitHubReleaseFeed(AppVersion.Current, () => settings.Read().IncludePreReleases);

        UpdateViewModel? updates = null;
        updates = new UpdateViewModel(_releases, AppVersion.Current, Path.Combine(DataDirectory, "updates"), msi =>
        {
            _snapshots?.Take("update");

            if (UpdateInstaller.Start(msi, Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Theseus.exe"),
                    Environment.ProcessId) is { } notStarted)
            {
                updates!.InstallFailed(notStarted);

                return;
            }

            MainWindow?.Close();
        });

        updates.Said = shell.Say;
        shell.Updates = updates;

        _updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(6);
            await updates.CheckQuietlyAsync();
        };
        _updateTimer.Start();
    }

    /// <summary>
    /// Serves a taskbar menu request. Bringing a tab to the front is a window-manager operation, so
    /// this copy of Theseus can do it alone rather than finding the running one and asking it to.
    /// </summary>
    private static void Focus(string sessionId)
    {
        var registry = new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe());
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
        _heartbeatTimer?.Stop();
        Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerModeChanged;

        if (_heartbeat is not null)
        {
            TheseusLog.Information("The longest UI stall this run was {Milliseconds:0} ms", _heartbeat.Longest.TotalMilliseconds);
        }

        if (Theseus.Model.Status.TheseusStatusFile.Read() is { } status && status.ProcessId == Environment.ProcessId)
        {
            Theseus.Model.Status.TheseusStatusFile.Write(status with { StoppedUtc = DateTimeOffset.UtcNow });
        }
        _usage?.Dispose();
        _resources?.Dispose();
        _attention?.Dispose();
        _updateTimer?.Stop();
        _releases?.Dispose();
        _ciStatus?.Dispose();
        _gitHubStatus?.Dispose();

        _locks?.Dispose();

        if (_staleStarts is not null)
        {
            await _staleStarts.DisposeAsync();
        }

        if (_lockSweep is not null)
        {
            await _lockSweep.DisposeAsync();
        }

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

    /// <summary>
    /// The machine setup check's notice of any guard missing, out of date or not run, or null; recorded as given, so the
    /// same findings are said once (guards-ship-with-theseus brief step 2). Read only: a guard is written only from Options.
    /// </summary>
    private static string? GuardNotice(SettingsStore settings)
    {
        try
        {
            var findings = GuardSetupCheck.ForUser().Findings();
            var notice = GuardSetupCheck.Notice(findings, settings.Read().GuardNoticeFor);

            if (notice is not null)
            {
                settings.Write(settings.Read() with { GuardNoticeFor = GuardSetupCheck.Signature(findings) });
            }

            return notice;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string LauncherPath => LauncherKit.Prepare(
        Path.Combine(AppContext.BaseDirectory, "Theseus.Launcher.exe"),
        Path.Combine(DataDirectory, "launcher"));

    // Headless runs (Nigel, 2026-11-24): the runner, its ledger and logs, the faces it keeps current, and what a run's
    // end, a breaker's trip or a refused queued start tells the board.
    // 7.3, all time recorded against the piece it was spent on: the sampler, now seeing Theseus's own windows and every
    // busy session, stamping each line and checkpointing what is open; the dated method break; lock waits taken out of
    // machine time; and starts nobody stopped, stopped once their card has been idle for eight hours.
    private void WireTimeRecording(ShellViewModel shell, RunLog runs, Theseus.Model.Attention.AttentionLog attention,
        Theseus.Model.Projects.StageReportBook stageReports, Theseus.Model.Projects.PieceEvents pieceEvents, Func<string, string?> pieceOf,
        Theseus.Model.Mcp.McpHandler mcp, Theseus.Model.Attention.WorkLog workLog, LockHistory lockHistory,
        Func<IReadOnlyList<Theseus.Model.Attention.AttentionInterval>> measured)
    {
        var breaks = Theseus.Model.Attention.MethodBreaks.Ensure(
            new Theseus.Model.Persistence.JsonLinesFile<Theseus.Model.Attention.MethodBreak>(Path.Combine(DataDirectory, "attention-methods.jsonl")),
            DateTimeOffset.UtcNow);
        mcp.MethodBreaksRecorded = () => breaks;
        mcp.LockWaits = () => Theseus.Model.Attention.LockWaits.From(lockHistory.Read(), [.. (shell.Snapshots?.Current.Cards ?? []).Select(card => card.Workstream)]);

        Theseus.Model.Attention.AttentionStamp StampOf(Workstream card) =>
            new(card.Project ?? shell.MemberOf(card.Key)?.Project, pieceOf(card.Key), stageReports.NowAtOf(card.Key)?.Stage?.ToString());

        _attention = new AttentionSampler(
            () => [.. shell.Board.Cards.Select(card => card.Workstream)],
            new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()),
            attention,
            new Theseus.Model.Attention.AttentionCheckpoint(Path.Combine(DataDirectory, "attention-open.json")),
            new Theseus.Model.Persistence.JsonLinesFile<Theseus.Model.Attention.AttentionGap>(Path.Combine(DataDirectory, "attention-gaps.jsonl")),
            Theseus.Model.Attention.SessionCards.Over(Path.Combine(DataDirectory, "runs.jsonl"), runs.Read),
            handle => AttentionSampler.FocusOf(handle, shell.AttentionFocus),
            StampOf);
        _attention.Sampled += cards => pieceEvents.Watch([.. cards, .. shell.Board.ArchivedWorkstreams]);
        _attention.Start();

        _staleStarts = new Timer(_ =>
        {
            try
            {
                var due = Theseus.Model.Attention.StaleStarts.Due(workLog.Read(), measured(), DateTimeOffset.UtcNow);

                foreach (var stop in due)
                {
                    workLog.Append(stop);
                    TheseusLog.Information("Stopped {Card}'s start of work, idle since {Since} ({Summary})", stop.Workstream, stop.At,
                        stop.Summary);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                TheseusLog.Warning(exception, "The check for starts nobody stopped could not run");
            }
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));
    }

    private void WireHeadless(ShellViewModel shell, ISettingsStore settings, Theseus.Model.Mcp.McpHandler mcp)
    {
        if (_launcher is null)
        {
            return;
        }

        var runLedger = new Theseus.Model.Running.RunLedger(Path.Combine(DataDirectory, "run-ledger.jsonl"));
        var runner = new Theseus.Model.Running.HeadlessRunner(
            runLedger,
            settings.Read,
            new SystemClock(),
            (request, line, exited) => Theseus.Model.Running.HeadlessProcess.Start(request, line, exited),
            Path.Combine(DataDirectory, "runs"))
        {
            Tripped = (key, trip) => Dispatcher.BeginInvoke(() => shell.BreakerTripped(key, trip)),
            Refused = (_, detail) => Dispatcher.BeginInvoke(() => shell.Say(detail)),
            Ended = _ => Dispatcher.BeginInvoke(shell.Refresh),
        };

        _launcher.Headless = runner;
        _launcher.PieceFor = workstream => shell.CurrentPieceOf(workstream.Key);
        _launcher.ForWorkOf = shell.UnnamedWorkFor;
        shell.RunLedger = runLedger;
        shell.Headless = runner;
        mcp.ToolCalled = runner.ToolCalled;
        shell.ShowRunOutput = (title, log) => new RunOutputWindow(title, log) { Owner = ActiveWindow }.Show();

        // The dispatcher keeps a running timer alive.
        _ = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(2),
            System.Windows.Threading.DispatcherPriority.Background,
            (_, _) =>
            {
                runner.Tick();
                shell.SyncHeadless();
            },
            Dispatcher);
    }
}
