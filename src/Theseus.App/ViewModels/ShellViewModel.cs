using Theseus.Model.Persistence;
using System.IO;
using System.Windows.Threading;
using Theseus.App.Services;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Colour;
using Theseus.Model.Launching;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Sessions;
using Theseus.Model.Settings;
using Theseus.Model.Stopping;

namespace Theseus.App.ViewModels;

/// <summary>The window's own state: what it shows, what it can start, and how it is painted.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly ISettingsStore _settings;
    private readonly HoldoutChecks _holdouts = new();

    // Why a verifier Theseus started failed to start, by card, until it starts (Nigel, 2026-11-23).
    private readonly Dictionary<string, string> _verifierStartFailures = new(StringComparer.OrdinalIgnoreCase);
    private readonly CardEventLog _cardEvents = new(Path.Combine(App.DataDirectory, "card-events.jsonl"));
    private IReadOnlyDictionary<string, ProjectBranchGrant> _branchGrants = new Dictionary<string, ProjectBranchGrant>();
    private readonly BackgroundProjectReads _projectReads;
    private bool _hasProjectsFolder;
    private readonly OwnerEventLog _ownerEvents = new(Path.Combine(App.DataDirectory, "owner-events.jsonl"));

    /// <summary>Sessions' requests to start cards the owner paused (sessions-run-the-project items 12 to 15).</summary>
    public StartRequestBook StartRequests { get; } =
        new(new StartRequestStore(Path.Combine(App.DataDirectory, "start-requests.json")), new Theseus.Model.Abstractions.SystemClock());
    private IReadOnlyList<SessionRun>? _refreshRuns;
    private string? _openProjectName;
    private readonly LaunchCoordinator _launcher;

    // Sessions launched and not yet seen in the registry, with when: only these can be at Claude Code's folder trust
    // question. Trust given to an added folder is never recorded, so the records alone would keep a running session
    // that the registry misses (after /clear, say) at that question for good.
    private readonly Dictionary<string, DateTimeOffset> _notYetRegistered = new(StringComparer.OrdinalIgnoreCase);
    private readonly IPlanStore _plans;
    private readonly IStopRequestStore _stopRequests = new StopRequestStore(StopRequestRoot.Default);
    private readonly IRunLog _runs;

    /// <summary>The questions sessions have open for the owner (1.6), shared with ask_owner and the hook.</summary>
    public Theseus.Model.Questions.OwnerQuestionStore Questions { get; } = new(Theseus.Model.Questions.OwnerQuestionRoot.Default);
    private bool _motionAllowed = true;

    /// <summary>The stops already told to exit (<see cref="ExitsTyped"/>).</summary>
    private readonly ExitsTyped _closed = new();

    /// <summary>Creates the shell over everything the window drives.</summary>
    public ShellViewModel(
        BoardViewModel board,
        SessionsViewModel sessions,
        ISettingsStore settings,
        LaunchCoordinator launcher,
        IPlanStore plans,
        IRunLog runs,
        ISessionTodoReader todos,
        ITabColourAllocator colours,
        RunEndings endings)
    {
        Board = board;
        _viewHost = new ProjectViewHost(board);
        _runs = runs;
        _todos = todos;
        _endings = endings;
        Sessions = sessions;
        _settings = settings;
        _launcher = launcher;
        _plans = plans;
        _colours = colours;
        _pullRequests = new PullRequestResolver(new GitRemoteReader());

        var dispatcher = Dispatcher.CurrentDispatcher;
        _projectReads = new BackgroundProjectReads(
            ProjectCatalog.Read,
            action => dispatcher.BeginInvoke(action),
            new RememberedProjects(Path.Combine(App.DataDirectory, "project-members.json")), PieceIds);
        _projectWatcher = new ProjectFolderWatcher(() => dispatcher.BeginInvoke(() =>
        {
            _projectReads.MarkStale();
            WireProjects();
        }), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1.5));
        _acceptances = new SpecAcceptanceStore(Path.Combine(App.DataDirectory, "spec-acceptances.json"));
        _reported = new ReportedAcceptanceStore(Path.Combine(App.DataDirectory, "reported-acceptances.json"));
        CloseProjectCommand = new RelayCommand(_ => CloseProject(), _ => IsProjectViewShown);
        // With no projects folder, New project opens the setup's folder step rather than sitting greyed out (first-run-setup),
        // and goes on to New project once the setup closes with a folder chosen.
        NewProjectCommand = new RelayCommand(_ =>
        {
            if (!FirstRun!.OpenForNewProject() || !string.IsNullOrWhiteSpace(_settings.Read().ProjectsFolder))
            {
                NewProject();
            }
        });
        BringProjectWindowForwardCommand = new RelayCommand(_ => BringProjectWindowForward(),
            _ => IsProjectOpen && _projectWindow.SessionId is not null && Sessions.Find(_projectWindow.SessionId) is not null);
        launcher.ReadableProjects = () => _projectReads.ReadableNames;
        // Asked at each start, from the settings as they are then; the card's own branch is named after its records folder
        // (review of PR 2c, finding 1). A card with a role of its own, or whose row's branch is none, gets none: Theseus
        // wrote it no branch to make (review of 1.1e PR 6, finding 7).
        launcher.BranchRulesFor = workstream =>
            workstream.Role == WorkstreamRole.None
            && !string.Equals(RowBranchOf(workstream), Theseus.Model.Proposals.ProposalRow.NoBranch, StringComparison.OrdinalIgnoreCase)
            && ProjectBranchRules.GrantedPrimary(workstream.Project, _settings.Read().ProjectBranchRules, PrimaryBranchOf) is { } primary
                ? ProjectBranchRules.Text(primary, workstream.Slug ?? workstream.Key,
                    ProjectBranchRules.GrantOf(workstream.Project, _settings.Read().ProjectBranchRules)!.Kind)
                : null;
        launcher.UnattendedFor = workstream => UnattendedProjects.IsOn(workstream.Project, _settings.Read().UnattendedProjects);
        _projectReads.Changed += (_, _) => WireProjectChoices();
        _theme = settings.Read().Theme;
        _isSessionsPanelOpen = !settings.Read().SessionsPanelCollapsed;
        _isToolbarVisible = !settings.Read().ToolbarHidden;
        _isStatusBarVisible = !settings.Read().StatusBarHidden;
        Board.ChainOf = key => Chains?.ChainName(key);
        Board.WaitsOnOwner = key => Chains?.NeedsYou.Any(row => string.Equals(row.Link.From, key, StringComparison.OrdinalIgnoreCase)) == true;
        _transcripts.Changed += (_, _) => ApplyTranscripts();

        Refreshing = new RefreshRun(() =>
            {
                Refresh();
                _ = CiStatus?.PollAsync(refresh: true);
            },
            async () => Updates is { } updates ? await updates.CheckForRefreshAsync() : "Theseus is not checking for new versions.",
            () => Notice,
            text => SetNotice(string.Equals(text, RefreshRun.Started, StringComparison.Ordinal) ? NoticeSeverity.Information : NoticeSeverity, text),
            async () => await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background));
        RefreshCommand = Refreshing.Command;
        FocusCardCommand = new RelayCommand(FocusCard, CanFocusCard);
        OpenJiraCommand = new RelayCommand(OpenJira, parameter => parameter is string);
        OpenPullRequestCommand = new RelayCommand(OpenPullRequest,
            parameter => parameter is PullRequestLink { Url: not null });

        StartCardCommand = new RelayCommand(StartCard, CanStartCard);
        SelectCardCommand = new RelayCommand(ShowCard);
        ShowCardLinksCommand = new RelayCommand(parameter => ShowCard(parameter, DrawerTab.Links));
        ToggleSessionsPanelCommand = new RelayCommand(_ => IsSessionsPanelOpen = !IsSessionsPanelOpen);
        StopCardCommand = new RelayCommand(StopCard, parameter => CardSteps(parameter).Count > 0);

        StartSelectedCommand = new ReasonedCommand(_ => StartSelected(), _ => SelectionReasons.Start(
            Chosen().Count + Board.ChosenProjects.Count,
            ChosenToStart().Count + (_launcher.CanLaunch ? Board.ChosenProjects.Count(project => project.StartPlan is { CanStart: true }) : 0)));
        StopSelectedCommand = new ReasonedCommand(_ => StopSelected(),
            _ => SelectionReasons.Stop(Chosen().Count + Board.ChosenProjects.Count,
                ChosenSteps().Count + Board.ChosenProjects.Count(project => _canStop.Contains(project.Name))));
        SelectAllCommand = new RelayCommand(_ => ChooseAll(true), _ => Board.ShownItems.Any(item => !item.IsSelected));
        ClearSelectionCommand = new RelayCommand(_ =>
        {
            if (!ProjectViewHost.ClearViewSelection(ProjectView))
            {
                ChooseAll(false);
            }
        }, _ => _viewHost.CanClearSelection(ProjectView));
        InvertSelectionCommand = new RelayCommand(_ => Invert(), _ => Board.ShownItems.Any());
        NextMatchCommand = new RelayCommand(_ => StepMatch(forward: true), _ => Board.Search.IsOn && IsBoardShown);
        PreviousMatchCommand = new RelayCommand(_ => StepMatch(forward: false), _ => Board.Search.IsOn && IsBoardShown);
        OpenMatchCommand = new RelayCommand(_ => OpenMatch(), _ => Board.CurrentMatch is not null && IsBoardShown);
        IncludeArchivedCommand = new RelayCommand(_ => Board.IncludeArchived(), _ => Board.Search.ShowsIncludeArchived);
        Board.Search.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BoardSearchViewModel.Filter))
            {
                CarrySearch(ProjectView);
            }
        };
        SelectLiveCommand = new ReasonedCommand(_ => SelectLive(), _ => SelectionReasons.SelectLive(Board.ShownItems.Count(item => item.IsLive)));
        ArchiveSelectedCommand = new ReasonedCommand(_ => ArchiveSelected(),
            _ => SelectionReasons.Archive(Board.ShowArchived, Chosen().Count, Chosen().Count(card => !card.IsLive)));
        RestoreSelectedCommand = new ReasonedCommand(_ => ArchiveSelected(), _ => SelectionReasons.Restore(Board.ShowArchived, Chosen().Count));
        VerifySelectedWithHoldoutsCommand = new RelayCommand(_ =>
            {
                VerifyWithHoldouts(Chosen()[0]);
                SaySkipped();
            },
            _ => Chosen() is [var only] && CanVerify(only));
        MarkSelectedPausedCommand = new ReasonedCommand(_ => MarkSelected(workstream => workstream with { IsPaused = true }, "paused"),
            _ => SelectionReasons.Mark(Chosen().Count, Chosen().Count(card => !card.IsPaused), "paused"));
        MarkSelectedBlockedCommand = new ReasonedCommand(_ => MarkSelected(workstream => workstream with { IsBlocked = true }, "blocked"),
            _ => SelectionReasons.Mark(Chosen().Count, Chosen().Count(card => !card.IsBlocked), "blocked"));
        ClearSelectedMarksCommand = new ReasonedCommand(_ => MarkSelected(FlaggedStart.Cleared, "unmarked"),
            _ => SelectionReasons.ClearMarks(Chosen().Count, Chosen().Count(card => card.IsPaused || card.IsBlocked)));
        FoldAllCommand = new RelayCommand(_ => FoldEvery(), _ => Board.Cards.Any(card => !card.IsCollapsed));
        UnfoldGridCommand = new RelayCommand(_ => Board.UnfoldGrid(),
            _ => Board.Rows.Any(row => row.IsCollapsed) || Board.StageHeaders.Any(header => header.IsCollapsed));
        PropertiesCommand = new RelayCommand(_ =>
        {
            ShowCard(ProjectSelection.OneCard(Board));
            SaySkipped();
        }, _ => ProjectSelection.OneCard(Board) is not null);
        OpenLogsFolderCommand = new RelayCommand(_ => OpenFolder(Path.Combine(App.DataDirectory, "logs")));
        OpenDataFolderCommand = new RelayCommand(_ => OpenFolder(App.DataDirectory));

        // Archive is on the card as well as in the details; deleting is not. One is reversible and
        // the everyday way to clear finished work off the board, and the other destroys a plan file
        // with no undo. A destructive button one click from Start, on a card somebody is scanning
        // past, is not a button - it is a trap.
        ArchiveCardCommand = new RelayCommand(ArchiveCard,
            parameter => parameter is WorkstreamCardViewModel { IsLive: false });

        Drawer = new DetailDrawerViewModel(plans, runs, new WorkflowRunReader(WorkflowRunReader.DefaultDirectory),
            card =>
            {
                Board.Persist(card);
                Refresh();
            },
            (card, archived) =>
            {
                Board.SetArchived(card, archived);
                Refresh();
                Notice = archived
                    ? $"Archived {card.Title}. It is under Archived until you restore it."
                    : $"Restored {card.Title}.";
            },
            card =>
            {
                var title = card.Title;
                var key = card.Key;

                Board.Remove(card);
                Chains?.Deleted(key);
                Refresh();
                Notice = $"Deleted {title}.";
            });
        Drawer.EventsOf = _cardEvents.For;
        Drawer.WhoStarts = WhoStartsCard;

        IReadOnlyList<GuardViewModel> guards = [.. Theseus.Model.Guards.GuardCatalog.All.Select(guard => new GuardViewModel(
            new Theseus.Model.Guards.GuardInstallation(guard, Theseus.Model.Guards.GuardInstallation.UserConfigFolder())))];
        Settings = new SettingsViewModel(settings, Refresh)
        {
            Tags = new TagsViewModel(Board.Tags),
            Guards = guards,
            AutoMode = new AutoModeViewModel(settings,
                new Theseus.Model.Guards.AutoModeEnvironment(Theseus.Model.Guards.GuardInstallation.UserConfigFolder())),
            LockTools = new LockOptionsViewModel(settings,
                () => [.. Board.Cards.Where(card => !card.IsArchived).Select(card => (card.Key, card.Title))]),
            FolderTrust = new FolderTrustViewModel(
                new Theseus.Model.Trust.BaseFolderTrust(
                    new Theseus.Model.Trust.ClaudeFolderTrust(Theseus.Model.Trust.ClaudeFolderTrust.UserConfigPath(),
                        Path.Combine(App.DataDirectory, "folder-trust-undo.json")),
                    settings,
                    () => _holdouts.Entries.Select(entry => entry.Folder).Append(HoldoutLocation.DefaultRoot())))
            {
                Said = text => Notice = text,
            },
        };
        FirstRun = new FirstRunViewModel(settings,
            new Theseus.Model.Setup.StopHookRegistration(Theseus.Model.Guards.GuardInstallation.UserConfigFolder(),
                Path.Combine(AppContext.BaseDirectory, "Theseus.Hook.exe")),
            guards,
            () => new Theseus.Model.Setup.ToolsCheck(
                program => Theseus.Model.Setup.ToolVersions.Of(program, settings.Read().ClaudeExecutablePath),
                () => Theseus.Model.Instructions.InstalledPlugins.Read(Theseus.Model.Guards.GuardInstallation.UserConfigFolder())
                    .Any(plugin => plugin.Name == "agentic-factory")).Run(),
            Refresh);
        FirstRun.FolderTrust = Settings.FolderTrust;
        Settings.OpenProjectHoldouts = OpenProjectHoldouts;
        Settings.HasProjectCard = project => Board.ProjectCards.Any(each => string.Equals(each.Name, project, StringComparison.OrdinalIgnoreCase));
        Drawer.TagsInUse = Board.Tags.InUse;
        Board.Tags.AskNewTag = () => AskText?.Invoke("New tag", "A tag: letters, digits and hyphens, such as security or waiting-on-dpo", string.Empty);
        Board.Tags.Say = message => Notice = message;
        Board.Tags.Changed += () =>
        {
            if (Drawer.Card is { } open)
            {
                Drawer.Reload(open);
            }
        };

        NewWorkstream = new NewWorkstreamViewModel(plans, colours,
            () => [.. Board.Stages],
            () => [.. Board.Areas],
            created =>
            {
                var into = TakeNewIntoProject();
                Refresh();
                Board.Place(created.Key, created.Stage, created.Area);

                if (created.ParentKey is { } parent)
                {
                    Chains?.FollowedOn(parent, created.Key, created.ReportTo);
                }

                Theseus.Model.Proposals.WorkstreamProposal? approved = null;

                if (created.ProposalId is { } proposal)
                {
                    approved = Chains?.Proposals?.Find(proposal);
                    Chains?.Proposals?.Approved(proposal, created.Key, created.BySession);
                }

                if (Board.Card(created.Key) is not { } card)
                {
                    Warn("The workstream was created but is not on the board yet.");

                    return;
                }

                var joined = approved is null ? null : JoinProposersProject(card, approved);

                if (into is not null && approved is null)
                {
                    AddToProject(card, into);
                }

                if (approved is not null && created.BySession)
                {
                    // Made by its own session, not by the owner, so nothing is told: the session has the answer already.
                    var by = Board.Card(approved.RequesterKey)?.Title ?? approved.RequesterKey;
                    var what = approved.Warnings.Count == 0
                        ? $"Created by {by}"
                        : $"Created by {by}; warnings: {string.Join(" ", approved.Warnings)}";
                    _cardEvents.Append(new CardEvent(DateTimeOffset.UtcNow, card.Key, what));
                    Theseus.Model.Diagnostics.TheseusLog.Information("{Card}: {What}", card.Key, what);
                    joined = joined is null ? $"{by} created {card.Title}." : $"{by} created {card.Title}. {joined}";
                }
                else if (approved is not null)
                {
                    Tell(Board.Card(approved.RequesterKey), OwnerEvents.Approved(approved.Request.Title, card.Title, card.Key));
                }

                if (created.StartNow)
                {
                    StartMany([card.Workstream], explain: !created.BySession);

                    if (joined is not null)
                    {
                        Extend(string.IsNullOrWhiteSpace(Notice) ? joined : $"{Notice} {joined}");
                    }

                    return;
                }

                Notice = joined ?? $"Created {card.Title} in {card.Column}.";
            },
            () => Chains?.TakenKeys ?? [],
            () => _settings.Read().BriefFolderName);

        NewWorkstream.PropertyChanged += OnNewWorkstreamChanged;
        SpawnFollowOnCommand = new RelayCommand(
            parameter => NewWorkstream.OpenFollowOn(((WorkstreamCardViewModel)parameter!).Workstream),
            parameter => parameter is WorkstreamCardViewModel { IsArchived: false });

        Instructions = new InstructionsViewModel();

        DayReport = new DayReportViewModel(runs, () => Workstreams(),
            sessionId => Sessions.Snapshot.WithSessionId(sessionId).Count > 0);
        MakeStandup();

        Time = new TimeViewModel(range => TimeSource?.Invoke(range) ?? Theseus.Model.Reporting.Time.TimeData.Empty,
            () => DateOnly.FromDateTime(DateTime.Now))
        {
            ShowCard = key => Board.Select(Board.Cards.FirstOrDefault(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase))),
        };

        // Anything already delivered when the board opens is a stop nobody finished. Held back until
        // agreed to; anything asked for from now on runs its course as normal.
        foreach (var request in _stopRequests.Handed())
        {
            _unconfirmed.Add(request.SessionId);
        }

        ConfirmStopsCommand = new RelayCommand(_ => ConfirmStops());
        AbandonStopsCommand = new RelayCommand(_ => AbandonStops());

        StartWithoutInputsCommand = new RelayCommand(_ =>
        {
            var held = _heldForInputs;
            var mode = _heldForInputsMode;
            var chosenOnTheCard = _heldForInputsChosenOnTheCard;

            _heldForInputs = [];
            InputsChanged();
            StartMany(held, evenIfWaiting: true, startMode: mode, chosenOnTheCard: chosenOnTheCard, trigger: "StartWithoutInputs");
        });

        SkipWaitingCommand = new RelayCommand(_ =>
        {
            var count = _heldForInputs.Count;

            _heldForInputs = [];
            InputsChanged();
            Notice = count == 1 ? "Left the waiting card unstarted." : $"Left {count} waiting cards unstarted.";
        });

        CollapseInactiveCommand = new ReasonedCommand(_ => Collapse(true),
            _ => SelectionReasons.FoldInactive(Board.Cards.Count(card => !card.IsLive && !card.IsCollapsed)
                + Board.ProjectCards.Count(project => Board.FoldsWhenInactive(project) && !project.IsCollapsed)));
        ExpandAllCommand = new ReasonedCommand(_ => Collapse(false), _ => SelectionReasons.UnfoldAll(Board.Cards.Count(card => card.IsCollapsed)
            + Board.ProjectCards.Count(project => project.IsCollapsed)));

        SelectProjectTabCommand = new RelayCommand(number => OpenTab(ProjectTabKeys.Numbered(number, TabNames().Count)),
            number => ProjectTabKeys.Numbered(number, TabNames().Count) is not null);
        NextProjectTabCommand = new RelayCommand(_ => OpenTab(ProjectTabKeys.Step(OpenTabIndex(), TabNames().Count, forward: true)),
            _ => ProjectTabKeys.Step(OpenTabIndex(), TabNames().Count, forward: true) is not null);
        PreviousProjectTabCommand = new RelayCommand(_ => OpenTab(ProjectTabKeys.Step(OpenTabIndex(), TabNames().Count, forward: false)),
            _ => ProjectTabKeys.Step(OpenTabIndex(), TabNames().Count, forward: false) is not null);
        MakeLanesEvenCommand = new ReasonedCommand(_ => MakeLanesEven(),
            _ => Board.StageHeaders.Any(header => Math.Abs(header.Weight - 1) > 0.001) || Board.Rows.Any(row => !double.IsNaN(row.Height))
                ? null
                : "The lanes are already even.");

        WireLanes();
        Board.LanesChanged += (_, _) => WireLanes();
    }


    /// <summary>The board this window shows.</summary>
    public BoardViewModel Board { get; }

    /// <summary>The sessions running right now.</summary>
    public SessionsViewModel Sessions { get; }

    /// <summary>The links between workstreams: the Chains tab, the cards' link lines and the drawer's Related section.</summary>
    public ChainsViewModel? Chains { get; set; }

    /// <summary>Brings a card's session to the front.</summary>
    public RelayCommand FocusCardCommand { get; }

    /// <summary>Opens the properties of the one selected card: Alt+Enter, as everywhere in Windows.</summary>
    public RelayCommand PropertiesCommand { get; }

    /// <summary>
    /// Asks before one card of a running project is stopped or started by hand (1.1e AC 10): the question and the action
    /// button's label; true when the action was chosen. Unset, nothing is stopped or started.
    /// </summary>
    public Func<string, string, bool>? ConfirmProjectCard { get; set; }

    /// <summary>The Jira issues and pull requests sessions recorded against their cards, with titles.</summary>
    public WorkItemBook? WorkItems { get; set; }

    /// <summary>The editor for the card being looked at.</summary>
    public DetailDrawerViewModel Drawer { get; }

    /// <summary>The settings panel.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>The Time window (7.4): every recorded minute, sliced and exported. Ctrl+J opens it.</summary>
    public TimeViewModel Time { get; }

    /// <summary>The composer for a workstream that does not exist yet.</summary>
    public NewWorkstreamViewModel NewWorkstream { get; }

    private IReadOnlyDictionary<string, IReadOnlyList<PieceCard>> _standingVerifiers =
        new Dictionary<string, IReadOnlyList<PieceCard>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Asks for one line of text: the dialog's title, the field's label, and what it starts with. Set by the app.</summary>
    public Func<string, string, string, string?>? AskText { get; set; }

    /// <summary>Back and Forward through the places the owner jumped to (1.1f I46).</summary>
    public ViewHistory History { get; } = new();
    private bool _goingTo;

    // The cards shown, as they are, then every other card on disk (archived, or hidden by the archive view) as not
    // running, so the tools can answer about any card (review of 1.1e PR 3, finding 10).
    private Dictionary<WorkstreamCardViewModel, string>? _published;
}
