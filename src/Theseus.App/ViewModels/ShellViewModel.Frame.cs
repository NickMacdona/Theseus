using System.Diagnostics;
using System.IO;
using Theseus.App.Services;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Repos;
using Theseus.Model.Settings;
using Theseus.Model.Usage;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    private readonly CommandSet _commands = new();
    private readonly GitRemoteReader _remotes = new();
    private CiStatusViewModel? _ciStatus;
    private readonly ClaudeAccountSource _account = new();
    private AppTheme _theme;
    private readonly NoticeLine _notice = new();
    private bool _isToolbarVisible;
    private bool _isStatusBarVisible;

    /// <summary>The account usage shown in the status bar.</summary>
    public UsageViewModel? Usage { get; set; }

    /// <summary>What the sessions and the machine are using, for the cards and the status bar.</summary>
    public ResourcesViewModel? Resources { get; set; }

    /// <summary>Where the board publishes itself at the end of each refresh, for the session tools to read.</summary>
    public BoardSnapshotSource? Snapshots { get; set; }

    /// <summary>The offer of a newer published build, under the notice line.</summary>
    public UpdateViewModel? Updates { get; set; }

    /// <summary>Re-reads everything on disk, and checks for a new version; disabled while it runs.</summary>
    public Command RefreshCommand => Refreshing.Command;

    /// <summary>Refresh as it runs: busy while the owner waits on it, for the busy cursor (board-small-changes item 1).</summary>
    public RefreshRun Refreshing { get; }

    /// <summary>Opens the folder Theseus writes its logs to.</summary>
    public Command OpenLogsFolderCommand { get; }

    /// <summary>Opens the folder Theseus keeps its board, settings and runs in.</summary>
    public Command OpenDataFolderCommand { get; }

    /// <summary>The board's recent notices, for the status bar's list.</summary>
    public NoticeLog Notices { get; } = new();

    /// <summary>Whether the toolbar is showing. Remembered between runs.</summary>
    public bool IsToolbarVisible
    {
        get => _isToolbarVisible;
        set
        {
            if (Set(ref _isToolbarVisible, value))
            {
                _settings.Write(_settings.Read() with { ToolbarHidden = !value });
            }
        }
    }

    /// <summary>Whether the status bar is showing. Remembered between runs.</summary>
    public bool IsStatusBarVisible
    {
        get => _isStatusBarVisible;
        set
        {
            if (Set(ref _isStatusBarVisible, value))
            {
                _settings.Write(_settings.Read() with { StatusBarHidden = !value });
            }
        }
    }

    /// <summary>The settings themselves, for the window position that is not anybody's to edit.</summary>
    public ISettingsStore SettingsStore => _settings;

    /// <summary>What the buttons do, and what to look at when one of them does nothing.</summary>
    public HelpViewModel Help { get; } = new();

    /// <summary>What a workstream's sessions read and can run.</summary>
    public InstructionsViewModel Instructions { get; }

    /// <summary>Which build is running, shown so an installed copy can be told from the last one.</summary>
    public string Version => AppVersion.Current;

    /// <summary>Where this copy of Theseus is installed, for About.</summary>
    public string InstallFolder => _folders.Install;

    /// <summary>Where Theseus keeps its board, settings, runs and logs, for About.</summary>
    public string DataFolder => _folders.Data;

    /// <summary>Opens the release page of the running version, which says what changed in it.</summary>
    public Command OpenReleaseNotesCommand { get; } = new(_ => Process.Start(new ProcessStartInfo(
        $"https://github.com/nigelbasel/Theseus/releases/tag/v{AppVersion.Current}") { UseShellExecute = true }));

    /// <summary>The same, with the build time spelled out.</summary>
    public string VersionDescribed => AppVersion.Described;

    /// <summary>What the last action did, shown in the status bar. Setting it says a notice of information.</summary>
    public string Notice
    {
        get => _notice.Text;
        private set => SetNotice(NoticeSeverity.Information, value);
    }

    /// <summary>How serious the last notice is, which sets its glyph and colour in the status bar (baseline W46, C17).</summary>
    public NoticeSeverity NoticeSeverity => _notice.Severity;

    private void SetNotice(NoticeSeverity severity, string text)
    {
        string before = _notice.Text;
        NoticeSeverity was = _notice.Severity;

        _notice.Say(severity, text);

        if (!string.Equals(before, text, StringComparison.Ordinal))
        {
            Raise(nameof(Notice));
            Notices.Add(text);
        }

        if (was != severity)
        {
            Raise(nameof(NoticeSeverity));
        }
    }

    private void Fail(string text) => SetNotice(NoticeSeverity.Error, text);

    // Text added to the notice keeps the notice's severity, so a warning stays one when more is said after it.
    private void Extend(string text) => SetNotice(_notice.SeverityToExtend, text);

    /// <summary>Which theme is in force. Applied immediately and remembered for next time.</summary>
    public AppTheme Theme
    {
        get => _theme;
        set
        {
            if (!Set(ref _theme, value))
            {
                return;
            }

            ThemeApplier.Apply(value);
            _settings.Write(_settings.Read() with { Theme = value });
        }
    }

    /// <summary>
    /// Which Claude account the sessions run as. A machine signs in once, so this is the board's
    /// account rather than any one session's. Signing out and in as another account changes it
    /// under a running Theseus, so it is re-read rather than remembered from startup.
    /// </summary>
    public string Account => _account.Current.Describe;

    /// <summary>Shows a warning in the status bar: something refused or missing, or the environment Theseus runs in (W46).</summary>
    public void Warn(string warning) => SetNotice(NoticeSeverity.Warning, warning);

    /// <summary>Shows news in the status bar, such as a report or a proposal arriving: information, not a warning.</summary>
    public void Say(string news) => Notice = news;

    /// <summary>Applies the remembered theme at startup.</summary>
    public void ApplyTheme() => ThemeApplier.Apply(_theme);

    /// <summary>Re-reads the plans, the board and the live sessions, here and now, for a command that reads the board next.</summary>
    public void Refresh() => Refreshes.Request();

    internal Theseus.App.Services.RefreshBatch Refreshes => _refreshes ??= new Theseus.App.Services.RefreshBatch(() => Reconcile.Run());

    /// <summary>Re-reads as Refresh does, with the reading off the window's thread, for a trigger that does not read the board next.</summary>
    public async void RefreshInBackground() => await Reconcile.RunInBackground();

    /// <summary>The line under the toolbar naming what the window is busy with.</summary>
    public BusyLineViewModel BusyLine { get; } = new();

    /// <summary>Runs a reading away from the window's thread. Set by the app; unset, a reading runs in place.</summary>
    public Func<Func<Action>, Task<Action>>? ReadOffThread { get; set; }

    /// <summary>Draws again what is already read, reading no file: the projection steps of <see cref="Refresh"/> alone.</summary>
    public void Rebuild() => Reconcile.Rebuild();

    /// <summary>
    /// Times start-up and every step of a refresh, and tells the UI-lag heartbeat which step held the thread; set by the
    /// app, so the heartbeat and start-up share it.
    /// </summary>
    public StepTimer Steps { get; set; } = new(TimeProvider.System, new StepLog(TheseusLog.Debug, TheseusLog.Information));

    /// <summary>The steps of a refresh, in the order they have always run, each named for the feature that owns it.</summary>
    public Reconciliation Reconcile => _reconcile ??= new Reconciliation(
    [
        new ReadingStep("board", "Board", () => { ForgetPublished(); return Board.Reading(); }),

        // A refresh replaces every card, so the new ones need telling where to report a tick. Wiring
        // this only when the grid changes left the selection count frozen at whatever it said before
        // the last refresh.
        new ReconcileStep("lanes", "Board", WireLanes, isProjection: true),
        new ReadingStep("sessions", "Sessions", Sessions.Reading),
        new ReadingStep("lifecycles", "Sessions", ReadLifecycles),
        new ReadingStep("projects", "Projects", ReadProjects),

        // Again, now each card's project is set: sessions read it there, and a card that seemed in no project had its
        // proposals wait for the owner.
        new ReadingStep("snapshot", "Board", ReadSnapshot, isDue: () => _published is not null),
        new ReconcileStep("regroup", "Board", Board.Regroup, isProjection: true),
        new ReadingStep("pull requests", "Workstreams", ReadPullRequests),
        new ReconcileStep("adoption", "Sessions", WireAdoption),

        // The strip is answered by what is on the board and which sessions are alive, and a refresh
        // changes both. Without this it would still name a session that had gone.
        new ReconcileStep("stops", "Sessions", StopsChanged, isProjection: true),
        new ReconcileStep("account", "Frame", () => SyncAccount()),
        new ReconcileStep("sweeps", "Sessions", () =>
        {
            _stores.StopRequests.Sweep(_clock.UtcNow, _closed.IsFinished);
            Tells.Waiting.Sweep(_clock.UtcNow, _ => true);
            LapseStartRequests();
        }),

        // Last, once lifecycles and the projects' running state are set, which its words read.
        new ReconcileStep("drawer", "Workstreams", Drawer.RefreshStart, isProjection: true),

        // A turn that ends is what lets a waiting duty go, so it is looked at on every refresh, not only by its timer.
        new ReconcileStep("duties", "Duties", TickDuties),
        new ReconcileStep("waiting", "Board", () => Chains?.WaitingForYou.Show(Board.Cards, ProjectTabs), isProjection: true),
    ], () => Steps, read => ReadOffThread is { } offThread ? offThread(read) : Task.FromResult(read()));

    private Reconciliation? _reconcile;
    private Theseus.App.Services.RefreshBatch? _refreshes;

    /// <summary>
    /// <para>Cheap enough to call whenever the window is looked at: two file timestamps unless something changed.</para>
    /// Notices a switch to the other account. The usage shown beside it belongs to whichever account
    /// was signed in when it was read, so it is thrown away rather than left to describe the account
    /// just left behind - which is the one reading that would send you back to the exhausted one.
    /// </summary>
    public void SyncAccount()
    {
        if (!_account.Refresh())
        {
            return;
        }

        Raise(nameof(Account));
        Notice = $"Signed in as {_account.Current.Describe}.";
        Usage?.RefreshCommand.Execute(null);
    }

    /// <summary>
    /// Says in a dialog why something pressed cannot be done, with a title that names what could not be done (baseline
    /// A5), or in the status bar when no dialog is set. Set by the app.
    /// </summary>
    public Action<string, string>? ExplainRefusal { get; set; }

    // A refusal only in the status line read as "nothing happens".
    private void Refuse(string title, string text)
    {
        if (ExplainRefusal is { } explain)
        {
            explain(title, text);
        }
        else
        {
            Warn(text);
        }
    }

    // The project view's refusals come through ProjectViewCommands without a title, so they get a general one.
    private void Refuse(string text) => Refuse("Can't do that yet", text);

    public System.Windows.Input.ICommand GoBackCommand => _goBack ??= _commands.Track(new Command(_ => GoTo(History.Back()), _ => History.CanGoBack, this));

    /// <summary>Forward ▶, Alt+Right and the mouse's forward button.</summary>
    public System.Windows.Input.ICommand GoForwardCommand => _goForward ??= _commands.Track(new Command(_ => GoTo(History.Forward()), _ => History.CanGoForward, this));

    private System.Windows.Input.ICommand? _goBack;
    private System.Windows.Input.ICommand? _goForward;

    /// <summary>Records a jump to a place in the open project: a link followed, or a tab switched (I46).</summary>
    public void Jumped(string? selection)
    {
        if (!_goingTo && _openProjectName is { } project)
        {
            History.Jump(new ViewPlace(project, ProjectView?.Grouping.ToString(), selection));
            _commands.RaiseAll();
        }
    }

    // Shows a place from the history without recording it as a new jump.
    private void GoTo(ViewPlace? place)
    {
        if (place is null)
        {
            return;
        }

        _goingTo = true;

        try
        {
            if (place.IsBoard)
            {
                CloseProject();

                return;
            }

            if (!string.Equals(_openProjectName, place.Project, StringComparison.OrdinalIgnoreCase))
            {
                OpenProject(place.Project!);
            }

            ProjectView?.GoTo(place.Lens, place.Selection);
        }
        finally
        {
            _goingTo = false;
            _commands.RaiseAll();
        }
    }

    private void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>Opens a file in its editor, saying so on the board when it cannot.</summary>
    public void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            Fail($"{path} could not be opened: {exception.Message}");
        }
    }

    /// <summary>
    /// The pull request and CI poller (pr-ci-status). Null until the app wires it, so a shell built in a test calls
    /// nothing on the network.
    /// </summary>
    public CiStatusViewModel? CiStatus
    {
        get => _ciStatus;
        set
        {
            if (_ciStatus is { } old)
            {
                old.Changed -= OnCiStatusChanged;
            }

            _ciStatus = value;

            if (value is not null)
            {
                value.Changed += OnCiStatusChanged;
            }

            Raise();
        }
    }

    private void OnCiStatusChanged(object? sender, EventArgs e) => ApplyCiStatus();

    /// <summary>Words every card's status again from the latest readings, without reading the repos' files again.</summary>
    private void ApplyCiStatus()
    {
        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            card.SetStatus(CiStatus is { } ci && card.StatusRepos.Count > 0 ? ci.StatusFor(card.StatusRepos) : Theseus.Model.CiStatus.CardStatus.None);
        }
    }

    /// <summary>
    /// The repos a card's status covers: the ones its branch line shows, its declared repos or else its working
    /// directory's, each with its origin remote.
    /// </summary>
    private IReadOnlyList<Theseus.Model.CiStatus.CardStatusRepo> StatusRepos(string? workingDirectory, IReadOnlyList<CardRepo> repos)
    {
        if (repos.Count > 0)
        {
            return [.. repos.Select(repo => new Theseus.Model.CiStatus.CardStatusRepo(repo.Name, repo.Branch, _remotes.ReadOriginUrl(repo.Path)))];
        }

        if (GitRepository.RootOf(workingDirectory) is not { } root)
        {
            return [];
        }

        return [new Theseus.Model.CiStatus.CardStatusRepo(new DirectoryInfo(root).Name, GitBranchReader.Read(root), _remotes.ReadOriginUrl(root))];
    }

    /// <summary>
    /// Whether cards may move. A board that is not being looked at should not keep the render thread
    /// awake, and a machine where animation has been switched off system-wide should be obeyed.
    /// </summary>
    public bool IsMotionAllowed
    {
        get => _motionAllowed;
        set
        {
            _motionAllowed = value;

            foreach (WorkstreamCardViewModel card in Board.Cards)
            {
                card.MotionAllowed = value;
            }
        }
    }
}
