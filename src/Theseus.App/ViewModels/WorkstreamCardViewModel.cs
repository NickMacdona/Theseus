using Theseus.Model.Domain;
using Theseus.Model.Projects.UseCases;
using Theseus.Model.Links;
using System.Windows.Input;
using Theseus.Model.Repos;
using Theseus.Model.Sessions;

namespace Theseus.App.ViewModels;

/// <summary>One card on the board.</summary>
public sealed class WorkstreamCardViewModel : ObservableObject, IBoardCard
{
    private Workstream _workstream;
    private SessionLifecycle _lifecycle = SessionLifecycle.NotStarted;
    private Theseus.Model.Questions.OwnerQuestion? _question;
    private Theseus.Model.Questions.PermissionPrompt? _prompt;
    private Theseus.Model.Projects.WhyStopped? _stopReason;
    private string _verifyToolTip = string.Empty;
    private string? _verifyOffReason;
    private DateTimeOffset? _branchRulesSince;
    private DateTimeOffset? _lastExitedUtc;
    private DateTimeOffset? _lastStartedUtc;
    private string _todoSummary = string.Empty;
    private string _headlessLine = string.Empty;
    private string _headlessDetail = string.Empty;
    private string _resources = string.Empty;
    private string _resourcesTooltip = string.Empty;
    private bool _stopPending;
    private bool _isStopping;
    private string _stopTooltip = string.Empty;
    private bool _canCloseNow;
    private string _handoffRenameTo = string.Empty;
    private string _runningAs = string.Empty;
    private string _clash = string.Empty;
    private string _linkedShare = string.Empty;
    private LinkLineText _links = LinkLineText.None;
    private bool _isLinkHighlighted;
    private string _restartCost = string.Empty;
    private string _resumeTooltip = string.Empty;
    private ICommand? _resumeCommand;
    private ICommand? _startFreshCommand;
    private ICommand? _toggleBlockedCommand;
    private ICommand? _toggleReopenTomorrowCommand;
    private ICommand? _spawnFollowOnCommand;
    private string _model = string.Empty;
    private bool _motionAllowed = true;
    private string _lostSessionName = string.Empty;
    private bool _isSelected;
    private bool _isAdoptTarget;
    private bool _isCollapsed;
    private IReadOnlyList<PullRequestLink> _pullRequests = [];
    private IReadOnlyList<CardItemRow> _jiraItems = [];
    private string _projectSource = string.Empty;
    private IReadOnlyList<CardItemRow> _pullRequestItems = [];
    private string _branch = string.Empty;
    private string _branchTooltip = string.Empty;
    private bool _branchesDiffer;
    private DateTimeOffset? _lifecycleSinceUtc;
    private IReadOnlyList<CardRepo> _repos = [];
    private IReadOnlyList<CardItemRow> _statusItems = [];
    private string _statusButtonText = string.Empty;
    private Theseus.Model.CiStatus.CiState _statusState = Theseus.Model.CiStatus.CiState.NotRead;
    private bool _isSearchDimmed;
    private IReadOnlyList<Theseus.Model.Primitives.TextSpan> _titleHighlights = [];
    private IReadOnlyList<TagChipViewModel> _tagChips = [];
    private string _moreTags = string.Empty;
    private string _moreTagsToolTip = string.Empty;
    private IReadOnlyList<TagMenuItemViewModel> _tagMenu = [];

    /// <summary>Creates a card over a workstream.</summary>
    public WorkstreamCardViewModel(Workstream workstream) => _workstream = workstream;

    /// <summary>The workstream the card shows.</summary>
    public Workstream Workstream
    {
        get => _workstream;
        set
        {
            if (Set(ref _workstream, value))
            {
                Raise(nameof(Key));
                Raise(nameof(IsBreakerTripped));
                Raise(nameof(RunsInTabByChoice));
                Raise(nameof(RunsHeadlessByChoice));
                Raise(nameof(RunsByDefault));
                Raise(nameof(FaceTooltip));
                Raise(nameof(Title));
                Raise(nameof(ColorHex));
                Raise(nameof(JiraKeys));
                Raise(nameof(VisibleJiraKeys));
                Raise(nameof(MoreJiraKeys));
                Raise(nameof(AllJiraKeys));
                Raise(nameof(IsBlocked));
                Raise(nameof(IsPaused));
                Raise(nameof(FlagText));
                Raise(nameof(PauseTooltip));
                Raise(nameof(ArchiveTooltip));
                Raise(nameof(ReopenTomorrow));
                Raise(nameof(Column));
                Raise(nameof(IsArchived));
                Raise(nameof(ArchiveLabel));
                Raise(nameof(Tags));
            }
        }
    }

    /// <summary>The owner's tags on the card (card-search-and-tags item 9).</summary>
    public IReadOnlyList<string> Tags => _workstream.Tags;

    /// <summary>The card's repos and their branches, read with its branch line, for the search to match (item 2).</summary>
    public IReadOnlyList<CardRepo> Repos
    {
        get => _repos;
        set => Set(ref _repos, value);
    }

    /// <summary>The card's repos as its pull request and CI status needs them: name, branch and origin (pr-ci-status).</summary>
    public IReadOnlyList<Theseus.Model.CiStatus.CardStatusRepo> StatusRepos { get; set; } = [];

    /// <summary>The status drop-down's rows: each repo's open pull request and newest CI run, or why they are unknown.</summary>
    public IReadOnlyList<CardItemRow> StatusItems
    {
        get => _statusItems;
        private set => Set(ref _statusItems, value);
    }

    /// <summary>What the status drop-down's button says, such as "PR 41 · ✓ CI passed"; empty when there is no status.</summary>
    public string StatusButtonText
    {
        get => _statusButtonText;
        private set => Set(ref _statusButtonText, value);
    }

    /// <summary>The worst CI state among the card's repos, which colours the button.</summary>
    public Theseus.Model.CiStatus.CiState StatusState
    {
        get => _statusState;
        private set => Set(ref _statusState, value);
    }

    /// <summary>Replaces the status, only when it has changed so an open menu is left alone.</summary>
    public void SetStatus(Theseus.Model.CiStatus.CardStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        StatusButtonText = status.ButtonText;
        StatusState = status.State;

        List<CardItemRow> rows = status.Rows.Select(row => new CardItemRow(row.Text, null, row.Url, tooltip: row.Tooltip)).ToList();

        if (!rows.Select(row => row.Display + row.Url + row.Tooltip).SequenceEqual(StatusItems.Select(row => row.Display + row.Url + row.Tooltip)))
        {
            StatusItems = rows;
        }
    }

    /// <summary>What the search reads of the card (item 2): title, key, project, area, Jira keys, tags, branches, repos.</summary>
    public Theseus.Model.Board.SearchableCard Searchable => new(
        Key, Title, _workstream.Project ?? string.Empty, Area, JiraKeys, Tags,
        [.. _repos.Select(repo => repo.Branch).OfType<string>()], [.. _repos.Select(repo => repo.Name)]);

    /// <summary>Whether a search is on that the card does not match, so it is dimmed (item 3, decision 1).</summary>
    public bool IsSearchDimmed
    {
        get => _isSearchDimmed;
        private set => Set(ref _isSearchDimmed, value);
    }

    /// <summary>Where the search's words fall in the title, to be highlighted (item 3); empty with no search.</summary>
    public IReadOnlyList<Theseus.Model.Primitives.TextSpan> TitleHighlights
    {
        get => _titleHighlights;
        private set
        {
            if (Set(ref _titleHighlights, value))
            {
                Raise(nameof(HasTitleHighlights));
            }
        }
    }

    /// <summary>Whether the search highlights part of the title, so it wraps rather than trims (review R4).</summary>
    public bool HasTitleHighlights => _titleHighlights.Count > 0;

    /// <summary>The tags shown under the title, at most three (card-search-and-tags item 11).</summary>
    public IReadOnlyList<TagChipViewModel> TagChips
    {
        get => _tagChips;
        private set
        {
            if (Set(ref _tagChips, value))
            {
                Raise(nameof(HasTags));
            }
        }
    }

    /// <summary>Whether it shows any tags.</summary>
    public bool HasTags => _tagChips.Count > 0;

    /// <summary>"+2" for the tags not shown, or empty.</summary>
    public string MoreTags
    {
        get => _moreTags;
        private set => Set(ref _moreTags, value);
    }

    /// <summary>The tags not shown, for the "+2" label's tooltip.</summary>
    public string MoreTagsToolTip
    {
        get => _moreTagsToolTip;
        private set => Set(ref _moreTagsToolTip, value);
    }

    /// <summary>Its menu's Tags ›, built as the menu opens (item 10).</summary>
    public IReadOnlyList<TagMenuItemViewModel> TagMenu
    {
        get => _tagMenu;
        set => Set(ref _tagMenu, value);
    }

    /// <summary>Shows its tags on its face, unchanged chips left in place.</summary>
    internal void ShowTags(IReadOnlyList<TagChipViewModel> chips, string more, string rest)
    {
        if (!chips.Select(chip => (chip.Tag, chip.ColourHex)).SequenceEqual(_tagChips.Select(chip => (chip.Tag, chip.ColourHex))))
        {
            TagChips = chips;
        }

        MoreTags = more;
        MoreTagsToolTip = rest;
    }

    /// <summary>Shows what the board's search makes of the card.</summary>
    internal void ShowSearch(bool dimmed, IReadOnlyList<Theseus.Model.Primitives.TextSpan> highlights)
    {
        IsSearchDimmed = dimmed;

        if (!highlights.SequenceEqual(_titleHighlights))
        {
            TitleHighlights = highlights;
        }
    }

    /// <summary>The workstream's key, and the drag payload — a plain string, never a custom type.</summary>
    public string Key => _workstream.Key;

    /// <summary>The card heading and the tab title.</summary>
    public string Title => _workstream.Title;

    /// <summary>The permanent colour stripe.</summary>
    public string ColorHex => _workstream.ColorHex;

    /// <summary>Every Jira issue this workstream touches.</summary>
    public IReadOnlyList<string> JiraKeys => _workstream.JiraKeys;

    /// <summary>The ones the card shows, which is the first few of them.</summary>
    public IReadOnlyList<string> VisibleJiraKeys => JiraKeyDisplay.Visible(JiraKeys);

    /// <summary>What to say about the ones it does not, or nothing when they all fit.</summary>
    public string MoreJiraKeys => JiraKeyDisplay.More(JiraKeys);

    /// <summary>All of them, so hiding some does not lose them.</summary>
    public string AllJiraKeys => JiraKeyDisplay.All(JiraKeys);

    /// <summary>The pull requests this workstream mentions, with somewhere to open them.</summary>
    public IReadOnlyList<PullRequestLink> PullRequests
    {
        get => _pullRequests;
        set => Set(ref _pullRequests, value);
    }

    /// <summary>The card's Jira issues, with titles where a session reported them, for its drop-down.</summary>
    public IReadOnlyList<CardItemRow> JiraItems
    {
        get => _jiraItems;
        private set
        {
            if (Set(ref _jiraItems, value))
            {
                Raise(nameof(JiraButtonText));
            }
        }
    }

    /// <summary>The card's pull requests, with titles where a session reported them, for its drop-down.</summary>
    public IReadOnlyList<CardItemRow> PullRequestItems
    {
        get => _pullRequestItems;
        private set
        {
            if (Set(ref _pullRequestItems, value))
            {
                Raise(nameof(PullRequestButtonText));
            }
        }
    }

    /// <summary>
    /// The card's branch line, worded in Core (<see cref="Theseus.Model.Repos.BranchLines"/>): "on main", "on
    /// user/feature · 3 repos" or "branches differ"; empty when there is nothing to show.
    /// </summary>
    public string Branch
    {
        get => _branch;
        set => Set(ref _branch, value);
    }

    /// <summary>What hovering the branch line says: the branch of each of the card's repos.</summary>
    public string BranchTooltip
    {
        get => _branchTooltip;
        set => Set(ref _branchTooltip, value);
    }

    /// <summary>Whether the card's repos are not all on the same branch.</summary>
    public bool BranchesDiffer
    {
        get => _branchesDiffer;
        set => Set(ref _branchesDiffer, value);
    }

    /// <summary>What the Jira drop-down's button says.</summary>
    public string JiraButtonText => JiraItems.Count == 1 ? JiraItems[0].Id : $"Jira {JiraItems.Count}";

    /// <summary>What the pull request drop-down's button says.</summary>
    public string PullRequestButtonText => PullRequestItems.Count == 1 ? PullRequestItems[0].Id : $"PRs {PullRequestItems.Count}";

    /// <summary>Replaces the drop-downs' rows, only when they have changed so an open menu is left alone.</summary>
    public void SetItems(IReadOnlyList<CardItemRow> jira, IReadOnlyList<CardItemRow> pullRequests)
    {
        if (!jira.Select(row => row.Display + row.Url).SequenceEqual(JiraItems.Select(row => row.Display + row.Url)))
        {
            JiraItems = jira;
        }

        // The tooltip is compared too: a PR that cannot be opened says why there, and the reason changes with the
        // card's repos.
        if (!pullRequests.Select(row => row.Display + row.Url + row.Tooltip)
                .SequenceEqual(PullRequestItems.Select(row => row.Display + row.Url + row.Tooltip)))
        {
            PullRequestItems = pullRequests;
        }
    }

    /// <summary>Whether the work is blocked, shown as a flag rather than a column.</summary>
    public bool IsBlocked => _workstream.IsBlocked;

    /// <summary>Whether the work is paused: set aside on purpose, keeping its stage.</summary>
    public bool IsPaused => _workstream.IsPaused;

    /// <summary>What the card says about its flags: Paused, Blocked, both, or nothing.</summary>
    public string FlagText => (IsPaused, IsBlocked) switch
    {
        (true, true) => "Paused · blocked",
        (true, false) => "Paused",
        (false, true) => "Blocked",
        _ => string.Empty,
    };

    /// <summary>Whether a whole-board Start includes this workstream, ticked in the card's menu.</summary>
    public bool ReopenTomorrow => _workstream.ReopenTomorrow;

    /// <summary>Which column the card belongs to.</summary>
    public string Column => _workstream.Column;

    /// <summary>Which row the card sits in, by name.</summary>
    public string Area => _workstream.Area ?? string.Empty;

    /// <summary>Whether this workstream has been put away.</summary>
    public bool IsArchived => _workstream.IsArchived;

    /// <summary>What the archive button says, which is the opposite when it is already away.</summary>
    public string ArchiveLabel => IsArchived ? "Restore" : "Archive";

    /// <summary>The question its session has open for the owner (1.6), or null; it is what the status line says while waiting.</summary>
    public Theseus.Model.Questions.OwnerQuestion? Question
    {
        get => _question;
        set
        {
            if (Set(ref _question, value))
            {
                RaiseStatus();
            }
        }
    }

    /// <summary>The prompt its session is stopped at in its tab (1.6), or null; while set, it is what the status line says.</summary>
    public Theseus.Model.Questions.PermissionPrompt? Prompt
    {
        get => _prompt;
        set
        {
            if (Set(ref _prompt, value))
            {
                RaiseStatus();
            }
        }
    }

    /// <summary>The status line's tooltip: the prompt, or the question with its options and why, when it waits on one.</summary>
    public string StatusToolTip => Lifecycle != SessionLifecycle.NeedsAttention
        ? StatusLine
        : Prompt is { } prompt
            ? Theseus.Model.Questions.QuestionWords.Detail(prompt)
            : Question is { } question
                ? Theseus.Model.Questions.QuestionWords.Detail(question)
                : StatusLine;

    /// <summary>What the session is doing right now.</summary>
    public SessionLifecycle Lifecycle
    {
        get => _lifecycle;
        set
        {
            if (Set(ref _lifecycle, value))
            {
                Raise(nameof(PrimaryAction));
                Raise(nameof(PlayTooltip));
                Raise(nameof(PauseTooltip));
                Raise(nameof(IsLive));
                Raise(nameof(ArchiveTooltip));
                Raise(nameof(ShowStop));
                Raise(nameof(IsWorking));
                Raise(nameof(IsRunning));
                RaiseStatus();
            }
        }
    }

    /// <summary>
    /// Whether a stop is under way for this card's session, from the moment it is asked until the session exits or
    /// the request is retired. The Stop icon gives way to a stopping icon that cannot be pressed, so a stop cannot be
    /// asked twice from the card (close-step AC 5).
    /// </summary>
    public bool IsStopping
    {
        get => _isStopping;
        set
        {
            if (Set(ref _isStopping, value))
            {
                Raise(nameof(ShowStop));
            }
        }
    }

    /// <summary>Whether the card offers its Stop icon: a live session with no stop under way.</summary>
    public bool ShowStop => IsLive && !IsStopping;

    /// <summary>Where the stop under way has got to, in the spec's words (close-step AC 6).</summary>
    public string StopTooltip
    {
        get => _stopTooltip;
        set => Set(ref _stopTooltip, value);
    }

    /// <summary>
    /// Whether Close now is offered: /exit was tried and typed nothing for certain. It tries once, only when pressed,
    /// and raises the terminal as it does (close-step AC 9).
    /// </summary>
    public bool CanCloseNow
    {
        get => _canCloseNow;
        set => Set(ref _canCloseNow, value);
    }

    /// <summary>Tries /exit once more for a stop whose last attempt typed nothing.</summary>
    public ICommand? CloseNowCommand { get; set; }

    /// <summary>When the current lifecycle state began, for the card's relative time line.</summary>
    public DateTimeOffset? LifecycleSinceUtc
    {
        get => _lifecycleSinceUtc;
        set
        {
            if (Set(ref _lifecycleSinceUtc, value))
            {
                RaiseStatus();
            }
        }
    }

    /// <summary>For a card not started today, when its last run ended, where that was recorded.</summary>
    public DateTimeOffset? LastExitedUtc
    {
        get => _lastExitedUtc;
        set
        {
            if (Set(ref _lastExitedUtc, value))
            {
                RaiseStatus();
            }
        }
    }

    /// <summary>For a card not started today, when its last run began.</summary>
    public DateTimeOffset? LastStartedUtc
    {
        get => _lastStartedUtc;
        set
        {
            if (Set(ref _lastStartedUtc, value))
            {
                RaiseStatus();
            }
        }
    }

    /// <summary>
    /// Whether this card should show movement: a session that is working, when movement is wanted at
    /// all. Held here rather than read from the system so that a board out of focus, or a machine
    /// where animation is switched off, simply stops moving.
    /// </summary>
    public bool IsWorking => _motionAllowed && Lifecycle == SessionLifecycle.Running;

    /// <summary>
    /// Whether a session is working, whatever the board is doing about movement.
    ///
    /// Separate from <see cref="IsWorking"/> because the two answer different questions. The banner
    /// says a session is running and must stay put when the window loses focus or the machine has
    /// animation switched off; only the movement across it is a matter of taste and battery.
    /// </summary>
    public bool IsRunning => Lifecycle == SessionLifecycle.Running;

    /// <summary>Whether movement is wanted at all right now.</summary>
    public bool MotionAllowed
    {
        get => _motionAllowed;
        set
        {
            if (Set(ref _motionAllowed, value))
            {
                Raise(nameof(IsWorking));
            }
        }
    }

    /// <summary>
    /// The name of a session running for this workstream that the board is not following, when there
    /// is one. A workstream whose session was restarted outside Theseus reads as finished otherwise,
    /// which is the one case where a card is wrong rather than merely quiet.
    /// </summary>
    public string LostSessionName
    {
        get => _lostSessionName;
        set => Set(ref _lostSessionName, value);
    }

    /// <summary>Attaches this workstream to the session running unattached for it.</summary>
    public ICommand? AdoptLostCommand { get; set; }

    /// <summary>Opens this card's duties.</summary>
    public ICommand? DutiesCommand { get; set; }

    /// <summary>The card as a project's start, stop and close see it.</summary>
    public CardOnBoard OnBoard => new(_workstream, IsLive);

    /// <summary>Whether a session is running, which is what disables Restart in favour of Focus.</summary>
    public bool IsLive => Lifecycle
        is SessionLifecycle.Launching
        or SessionLifecycle.Running
        or SessionLifecycle.Idle
        or SessionLifecycle.NeedsAttention;

    /// <summary>Whether this card is the one the next Adopt will attach a session to.</summary>
    public bool IsAdoptTarget
    {
        get => _isAdoptTarget;
        set => Set(ref _isAdoptTarget, value);
    }

    /// <summary>
    /// Whether the user has ticked this card for a bulk Start or Stop.
    ///
    /// This is the whole of how Theseus decides what "start these" means. It replaced a rule that
    /// worked out which cards to start from which column they were in, which was a guess about the
    /// board's shape and got it wrong for any board whose last column was not the only one to leave
    /// alone.
    /// </summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (Set(ref _isSelected, value))
            {
                SelectionChanged?.Invoke();
            }
        }
    }

    /// <summary>
    /// Raised when this card is ticked or unticked, so the buttons that act on a selection can say
    /// how many they would affect and refuse when that is none.
    /// </summary>
    public Action? SelectionChanged { get; set; }

    /// <summary>A drag of the card carries its key.</summary>
    public string DragPayload => Key;

    /// <summary>
    /// Whether the card is folded down to its title.
    ///
    /// Not persisted, and not the same question as whether the row is collapsed. This is a view of
    /// the board taken on demand — "show me what is running" — and a board that reopened with cards
    /// folded from yesterday would be hiding work for a reason nobody could remember.
    /// </summary>
    public bool IsCollapsed
    {
        get => _isCollapsed;
        set => Set(ref _isCollapsed, value);
    }

    /// <summary>
    /// What the session says it is working on, taken from the list it keeps for itself. Busy and
    /// idle say whether a session is thinking; this says what about, which is what decides whether
    /// a tab is worth opening.
    /// </summary>
    public string TodoSummary
    {
        get => _todoSummary;
        set => Set(ref _todoSummary, value);
    }

    /// <summary>
    /// What the running session is using: processor, memory, I/O and agents at work. Empty while
    /// the session is not running.
    /// </summary>
    public string Resources
    {
        get => _resources;
        set => Set(ref _resources, value);
    }

    /// <summary>The processes behind <see cref="Resources"/>, busiest first.</summary>
    public string ResourcesTooltip
    {
        get => _resourcesTooltip;
        set => Set(ref _resourcesTooltip, value);
    }

    /// <summary>
    /// What the running session calls itself, when that is no longer what the card calls it. A tab
    /// cannot be renamed once it is open, so a rename shows here until the session is restarted.
    /// </summary>
    public string RunningAs
    {
        get => _runningAs;
        set => Set(ref _runningAs, value);
    }

    /// <summary>
    /// What this workstream shares with another that it probably should not - most importantly a
    /// handover document, where two sessions will overwrite one another in silence.
    /// </summary>
    public string Clash
    {
        get => _clash;
        set => Set(ref _clash, value);
    }

    /// <summary>
    /// The Jira issues this card shares with cards it is linked to. Deliberate, so said quietly rather
    /// than as a clash, but kept visible.
    /// </summary>
    public string LinkedShare
    {
        get => _linkedShare;
        set => Set(ref _linkedShare, value);
    }

    /// <summary>The card's one line about its links: whether it is ready or waiting, and where it came from.</summary>
    public LinkLineText Links
    {
        get => _links;
        set
        {
            if (Set(ref _links, value))
            {
                Raise(nameof(LinkLine));
                Raise(nameof(LinkTooltip));
                Raise(nameof(IsLinkReady));
            }
        }
    }

    /// <summary>The link line's text; empty for a card with no links.</summary>
    public string LinkLine => _links.Text;

    /// <summary>Every link on the card, one per line.</summary>
    public string LinkTooltip => _links.Tooltip;

    /// <summary>Whether every input has been accepted and the card has not run since. Shown, never acted on.</summary>
    public bool IsLinkReady => _links.IsReady;

    /// <summary>Whether the card's newest run ended unexpectedly, which turns a missing report into a lost one.</summary>
    public bool LastRunCrashed { get; set; }

    /// <summary>Whether the card sits in the board's last stage.</summary>
    public bool IsInLastStage { get; set; }

    /// <summary>Whether the pointer is over a card linked to this one, so it is outlined.</summary>
    public bool IsLinkHighlighted
    {
        get => _isLinkHighlighted;
        set => Set(ref _isLinkHighlighted, value);
    }

    /// <summary>
    /// Whether a stop request for this session is written and not yet collected.
    ///
    /// It is shown because the wait is otherwise invisible and can run to minutes: a working session
    /// is handed its request when its turn ends, and until then a board that has been asked looks
    /// exactly like one that has not.
    /// </summary>
    public bool StopPending
    {
        get => _stopPending;
        set
        {
            if (Set(ref _stopPending, value))
            {
                RaiseStatus();
            }
        }
    }

    /// <summary>The card third line: what the session is doing, and for how long.</summary>
    public string StatusLine => StopPending
        ? Lifecycle switch
        {
            SessionLifecycle.Idle => "stopping — waiting for the turn it was given to end",
            SessionLifecycle.NeedsAttention => "stopping — answer it first",
            _ => "stopping when this turn ends — press Stop again to cut in",
        }
        : StopReason is { } reason && !IsLive
            ? reason.Line
            : Lifecycle switch
        {
        SessionLifecycle.NotStarted => CardLifecycle.NotStartedLine(LastExitedUtc, LastStartedUtc, DateTimeOffset.UtcNow),
        SessionLifecycle.Launching => "launching",
        SessionLifecycle.Running => Since("busy"),
        SessionLifecycle.Idle => Since("idle"),
        SessionLifecycle.NeedsAttention => Prompt is { } prompt
            ? Theseus.Model.Questions.QuestionWords.Card(prompt)
            : Question is { } question
                ? Theseus.Model.Questions.QuestionWords.Card(question)
                : Since("waiting for you"),
        SessionLifecycle.Ended => Since("ended"),
        SessionLifecycle.Ghost => "ended unexpectedly",
        _ => string.Empty,
    };

    /// <summary>
    /// What resuming this session would cost, for the button that would do it. Empty while the
    /// session is running, when Restart is not on offer and the number would only be noise.
    /// </summary>
    public string RestartCost
    {
        get => _restartCost;
        set => Set(ref _restartCost, value);
    }

    /// <summary>Whether there is a conversation on disk for Resume to reopen.</summary>
    public bool CanResume { get; set; }

    /// <summary>What resuming would cost, for the menu entry that would do it.</summary>
    public string ResumeTooltip
    {
        get => _resumeTooltip;
        set => Set(ref _resumeTooltip, value);
    }

    /// <summary>Starts this workstream by reopening its last conversation, whatever the board's default.</summary>
    public ICommand? ResumeCommand
    {
        get => _resumeCommand;
        set => Set(ref _resumeCommand, value);
    }

    /// <summary>Starts this workstream in a new conversation pointed at its handoff, whatever the board's default.</summary>
    public ICommand? StartFreshCommand
    {
        get => _startFreshCommand;
        set => Set(ref _startFreshCommand, value);
    }

    /// <summary>Marks the work paused, or not, from the card's menu.</summary>
    public ICommand? TogglePausedCommand { get; set; }

    /// <summary>Marks the work blocked, or not, from the card's menu.</summary>
    public ICommand? ToggleBlockedCommand
    {
        get => _toggleBlockedCommand;
        set => Set(ref _toggleBlockedCommand, value);
    }

    /// <summary>Includes the workstream in a whole-board Start, or not, from the card's menu.</summary>
    public ICommand? ToggleReopenTomorrowCommand
    {
        get => _toggleReopenTomorrowCommand;
        set => Set(ref _toggleReopenTomorrowCommand, value);
    }

    /// <summary>The play button's tooltip: what it does, and what resuming would cost.</summary>
    public string PlayTooltip => StopReason?.Kind switch
    {
        Theseus.Model.Projects.WhyStoppedKind.Done when !IsLive && Workstream.Project is null => "Restart for more work: asks what the more work is",
        Theseus.Model.Projects.WhyStoppedKind.ProjectStopped when !IsLive => "Start its project as it was when stopped",
        _ => string.IsNullOrWhiteSpace(RestartCost)
            ? $"{PrimaryAction} this workstream's session"
            : $"{PrimaryAction} this workstream's session. {RestartCost}",
    };

    /// <summary>
    /// Why it is stopped, when that is more than its own line says (1.1e AC 12): done, its project stopped, or stopped by
    /// the owner while its project ran. Set by the shell with the lifecycles; null while it runs.
    /// </summary>
    public Theseus.Model.Projects.WhyStopped? StopReason
    {
        get => _stopReason;
        set
        {
            if (Set(ref _stopReason, value))
            {
                RaiseStatus();
                Raise(nameof(PrimaryAction));
                Raise(nameof(PlayTooltip));
                Raise(nameof(IsDone));
            }
        }
    }

    /// <summary>Whether it is done: its face is muted, as a pinned project's is, and it stays where the owner put it.</summary>
    public bool IsDone => _stopReason?.Kind == Theseus.Model.Projects.WhyStoppedKind.Done;

    /// <summary>The pause button's tooltip, which depends on whether a session is running.</summary>
    public string PauseTooltip => IsLive
        ? "Pause: stop this session with a handoff, and mark the card paused"
        : IsPaused
            ? "Paused. Click to clear the mark"
            : "Mark as paused: set aside on purpose, keeping its stage";

    /// <summary>The archive button's tooltip, which says why while it is disabled (W13, C-m1).</summary>
    public string ArchiveTooltip => IsArchived
        ? "Restore this workstream to the board"
        : IsLive
            ? "Archive: stop its session first. A workstream with a session running cannot be archived."
            : "Archive: take this workstream off the board without losing anything";

    /// <summary>Pauses the card: stops a running session with a handoff and marks it paused.</summary>
    public ICommand? PauseCommand { get; set; }

    /// <summary>The card menu's Pause or Unpause, which acts on the selection when this card is in it.</summary>
    public ICommand? MenuPauseCommand { get; set; }

    /// <summary>Opens the card's properties, from its menu or Alt+Enter.</summary>
    public ICommand? PropertiesCommand { get; set; }

    /// <summary>Creates a verifier card for this card's change, from its menu (verifier-card AC 9).</summary>
    public ICommand? VerifyWithHoldoutsCommand { get; set; }

    /// <summary>
    /// Independent check…'s tooltip on the card's menu: what it does, or, while it is off, why (1.1e AC 6a), as the
    /// shell last found it.
    /// </summary>
    public string VerifyToolTip
    {
        get => _verifyToolTip;
        set => Set(ref _verifyToolTip, value);
    }

    /// <summary>
    /// Why Independent check… cannot run on this card, or null when it can: the dimmer second line of the card menu's item,
    /// since a disabled menu item's tooltip alone is not plain view.
    /// </summary>
    public string? VerifyOffReason
    {
        get => _verifyOffReason;
        set => Set(ref _verifyOffReason, value);
    }

    /// <summary>When its project was granted branch rules, while they apply, or null (1.1e AC 12b).</summary>
    public DateTimeOffset? BranchRulesSince
    {
        get => _branchRulesSince;
        set
        {
            if (Set(ref _branchRulesSince, value))
            {
                Raise(nameof(BranchRulesMark));
                Raise(nameof(BranchRulesToolTip));
            }
        }
    }

    /// <summary>"project branch rules" while they apply, else empty: a small mark on the card.</summary>
    public string BranchRulesMark => _branchRulesSince is null ? string.Empty : Theseus.Model.Projects.ProjectBranchRules.Mark;

    /// <summary>The mark's tooltip, with the grant's date.</summary>
    public string BranchRulesToolTip => _branchRulesSince is { } since
        ? $"Granted by you on {since.ToLocalTime():d MMM yyyy}: this card may branch off its project's primary branch, push, and merge back without asking"
        : string.Empty;

    /// <summary>Add to project…: adds the card's row to a project's file (1.1c AC 7).</summary>
    public ICommand? AddToProjectCommand { get; set; }

    /// <summary>Remove from project: removes the card's rows from its project's file (1.1c AC 7).</summary>
    public ICommand? RemoveFromProjectCommand { get; set; }

    /// <summary>Convert to project…: a new project with this card as its first workstream (1.1c AC 7).</summary>
    public ICommand? ConvertToProjectCommand { get; set; }

    private string _dutyText = string.Empty;
    private string? _dutyToolTip;

    /// <summary>Its duties on its face, one line each, such as "↻ Re-triage · every 2 h · next 23:30"; empty when it has none.</summary>
    public string DutyText
    {
        get => _dutyText;
        set => Set(ref _dutyText, value);
    }

    /// <summary>Each duty's instruction and who set it.</summary>
    public string? DutyToolTip
    {
        get => _dutyToolTip;
        set => Set(ref _dutyToolTip, value);
    }

    /// <summary>
    /// The project a scenario writer works for, which no project file names, so its <see cref="Workstream"/> carries none:
    /// the board's search finds its project through it.
    /// Null for every other card.
    /// </summary>
    public string? ProjectOfRole { get; set; }

    /// <summary>
    /// Where its project slug's work was read, branch and commit (project-view AC 5); empty for a card in no readable
    /// project.
    /// </summary>
    public string ProjectSource
    {
        get => _projectSource;
        set
        {
            if (Set(ref _projectSource, value))
            {
                Raise(nameof(FaceTooltip));
            }
        }
    }

    /// <summary>The card face's tooltip: its working directory, and for a project card where its work was read.</summary>
    public string FaceTooltip => _projectSource.Length == 0
        ? _workstream.WorkingDirectory
        : $"{_workstream.WorkingDirectory}{Environment.NewLine}{_projectSource}";

    /// <summary>
    /// The handover file name the card's menu offers to rename to, to match its title, or empty when none is offered
    /// (handoff-names AC 5).
    /// </summary>
    public string HandoffRenameTo
    {
        get => _handoffRenameTo;
        set
        {
            if (Set(ref _handoffRenameTo, value))
            {
                Raise(nameof(HandoffRenameToolTip));
            }
        }
    }

    /// <summary>The rename item's tooltip, naming the file; its label is fixed (W30, G62).</summary>
    public string HandoffRenameToolTip =>
        $"Rename this card's handover file to {System.IO.Path.GetFileName(_handoffRenameTo)}, to match its title. Only while its session is not running.";

    /// <summary>Renames the card's handover file to match its title (handoff-names AC 6).</summary>
    public ICommand? RenameHandoffCommand { get; set; }

    /// <summary>Opens the New dialog with this card as the parent, from the card's menu.</summary>
    public ICommand? SpawnFollowOnCommand
    {
        get => _spawnFollowOnCommand;
        set => Set(ref _spawnFollowOnCommand, value);
    }

    /// <summary>
    /// Which model the session is running — "Opus 5", "Fable 5.1" — read off the end of its
    /// transcript, which is the only place it is recorded. Empty when there is no transcript yet.
    /// </summary>
    public string Model
    {
        get => _model;
        set => Set(ref _model, value);
    }

    /// <summary>The single button the card offers on hover.</summary>
    public string PrimaryAction => IsLive ? "Focus" : StopReason?.Kind switch
    {
        Theseus.Model.Projects.WhyStoppedKind.Done when Workstream.Project is null => "Restart for more work",
        Theseus.Model.Projects.WhyStoppedKind.ProjectStopped => "Start its project",
        _ => DefaultAction,
    };

    private string DefaultAction => Lifecycle switch
    {
        SessionLifecycle.NotStarted => "Start",
        SessionLifecycle.Ended or SessionLifecycle.Ghost => "Restart",
        _ => "Focus",
    };

    private void RaiseStatus()
    {
        Raise(nameof(StatusLine));
        Raise(nameof(StatusToolTip));
    }

    private string Since(string verb)
    {
        string elapsed = Converters.RelativeTimeConverter.Format(LifecycleSinceUtc, DateTimeOffset.UtcNow);

        return string.IsNullOrEmpty(elapsed) ? verb : $"{verb} {elapsed}";
    }

    /// <summary>The card's headless run: going, queued or ended, with its measured tokens and cost; empty for none.</summary>
    public string HeadlessLine
    {
        get => _headlessLine;
        set
        {
            if (Set(ref _headlessLine, value))
            {
                Raise(nameof(HasHeadlessLine));
            }
        }
    }

    /// <summary>Whether the card shows a headless line.</summary>
    public bool HasHeadlessLine => _headlessLine.Length > 0;

    /// <summary>The headless run's latest line of text or tool call, while it goes.</summary>
    public string HeadlessDetail
    {
        get => _headlessDetail;
        set => Set(ref _headlessDetail, value);
    }

    /// <summary>Whether the card's breaker has tripped, so its menu offers Reset.</summary>
    public bool IsBreakerTripped => Workstream.Breaker is not null;

    /// <summary>Run mode › Tab: this card runs in a tab from its next start.</summary>
    public ICommand? RunInTabCommand { get; set; }

    /// <summary>Run mode › Headless: this card runs headless from its next start.</summary>
    public ICommand? RunHeadlessCommand { get; set; }

    /// <summary>Run mode › Project default: this card takes its project's or its role's mode.</summary>
    public ICommand? RunByDefaultCommand { get; set; }

    /// <summary>Open in a tab: ends the card's headless run and resumes its conversation in a tab.</summary>
    public ICommand? OpenInTabCommand { get; set; }

    /// <summary>Output…: the card's headless run's output.</summary>
    public ICommand? ShowOutputCommand { get; set; }

    /// <summary>Reset breaker: clears the card's tripped breaker.</summary>
    public ICommand? ResetBreakerCommand { get; set; }

    /// <summary>Whether the card's own mode is Tab.</summary>
    public bool RunsInTabByChoice => Workstream.RunMode == Theseus.Model.Domain.RunMode.Tab;

    /// <summary>Whether the card's own mode is Headless.</summary>
    public bool RunsHeadlessByChoice => Workstream.RunMode == Theseus.Model.Domain.RunMode.Headless;

    /// <summary>Whether the card has no mode of its own.</summary>
    public bool RunsByDefault => Workstream.RunMode is null;
}
