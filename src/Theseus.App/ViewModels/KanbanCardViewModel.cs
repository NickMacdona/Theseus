using System.Windows.Input;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One card of the projects kanban: a piece of work, which is the project view's own box (<see cref="PieceNodeViewModel"/>)
/// with the links of its board card (projects-kanban spec AC 16 to 19). It works out no state; its button and menu are
/// the box's.
/// </summary>
public sealed class KanbanCardViewModel : ObservableObject
{
    private readonly Action<string>? _focusCard;
    private readonly Action<KanbanCardViewModel>? _sizeChanged;
    private bool _isRealised;
    private bool _isShown = true;
    private KanbanCardSize _size;
    private int _drawnVersion;

    internal KanbanCardViewModel(PieceNodeViewModel box, KanbanColumn column, string projectTitle, KanbanCardLinks links,
        Action open, Action<string>? focusCard = null, KanbanCardSize size = KanbanCardSize.Expanded,
        Action<KanbanCardViewModel>? sizeChanged = null)
    {
        Box = box;
        Column = column;
        ProjectTitle = projectTitle;
        Links = links;
        _focusCard = focusCard;
        _size = size;
        _sizeChanged = sizeChanged;
        OpenCommand = new Command(_ => open());
        FocusCommand = new Command(_ => Focus(), _ => HasFocus);
        NextSizeCommand = new Command(_ => Size = Size switch
        {
            KanbanCardSize.Collapsed => KanbanCardSize.Expanded,
            KanbanCardSize.Expanded => KanbanCardSize.AllDetails,
            _ => KanbanCardSize.Collapsed,
        });
        _drawnVersion = box.Version;
    }

    /// <summary>The project view's box for the piece.</summary>
    public PieceNodeViewModel Box { get; private set; }

    /// <summary>The column it sits in.</summary>
    public KanbanColumn Column { get; private set; }

    /// <summary>Its project's title.</summary>
    public string ProjectTitle { get; private set; }

    /// <summary>Its board card's links.</summary>
    public KanbanCardLinks Links { get; private set; }

    /// <summary>Its title.</summary>
    public string Title => Box.Title.Length > 0 ? Box.Title : Box.Name;

    /// <summary>Its state, which orders the cards in a cell (AC 20).</summary>
    public StageNodeState State => Box.State;

    /// <summary>Its kind, which the filter chooses by.</summary>
    public PieceKind Kind => Box.Kind;

    /// <summary>Whether a session is working on it now: what Running only shows.</summary>
    public bool IsRunning => State == StageNodeState.Busy;

    /// <summary>
    /// Whether it is drawn in full. A card stands as a plain frame of its size until it comes near the view, since every
    /// card drawn in full costs layout time; once drawn it stays drawn.
    /// </summary>
    public bool IsRealised
    {
        get => _isRealised;
        set => Set(ref _isRealised, value || _isRealised);
    }

    /// <summary>Whether the filter shows it.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => Set(ref _isShown, value);
    }

    /// <summary>"⑂ nigel/feature", or empty: the piece's branch, else its board card's branch line.</summary>
    public string BranchText => PieceBranch is { } branch ? $"⑂ {branch}" : Links.Branch.Length > 0 ? $"⑂ {Links.Branch}" : string.Empty;

    /// <summary>Whether the branch shows.</summary>
    public bool HasBranch => BranchText.Length > 0;

    /// <summary>The branch's tooltip.</summary>
    public string BranchToolTip => PieceBranch is { } branch ? $"Its branch: {branch}" : Links.BranchToolTip;

    private string? PieceBranch => Box.Piece.Branch is { Length: > 0 } branch && !string.Equals(branch, "none", StringComparison.OrdinalIgnoreCase)
        ? branch
        : null;

    /// <summary>Whether its CI status shows.</summary>
    public bool HasCi => Links.CiText.Length > 0;

    /// <summary>Whether it has Jira items.</summary>
    public bool HasJira => Links.Jira.Count > 0;

    /// <summary>The Jira button's words: the key, or "Jira n".</summary>
    public string JiraText => Links.Jira.Count == 1 ? Links.Jira[0].Id : $"Jira {Links.Jira.Count}";

    /// <summary>Whether it has pull requests that its CI rows do not already list.</summary>
    public bool HasPullRequests => !HasCi && Links.PullRequests.Count > 0;

    /// <summary>The pull request button's words.</summary>
    public string PullRequestText => Links.PullRequests.Count == 1 ? Links.PullRequests[0].Id : $"PRs {Links.PullRequests.Count}";

    /// <summary>Open records, as the box offers it; null when it has no records folder.</summary>
    public PieceActionViewModel? Records => Box.Actions.FirstOrDefault(action => action.Label == "Open records" && action.IsEnabled);

    /// <summary>Whether ▤ Records shows.</summary>
    public bool HasRecords => Records is not null;

    /// <summary>Its review and tests, pass by pass, on its card: "Review: 3 passes, 7 findings, all fixed · Tests: …"; empty with none.</summary>
    public string VerifierText => Box.Piece.Checks.HasAny ? Box.Piece.Checks.Summary : string.Empty;

    /// <summary>Whether its review and tests line shows.</summary>
    public bool HasVerifier => VerifierText.Length > 0;

    /// <summary>Its button: the folded box's primary action (AC 19).</summary>
    public PieceActionViewModel? PrimaryAction => Box.PrimaryAction;

    /// <summary>Its right-click menu: every action of the open box, in the same order (AC 19).</summary>
    public IReadOnlyList<MenuEntryViewModel> MenuEntries => MenuAccessKeys.For(Box.Actions);

    /// <summary>The card whose session is doing its current stage, its checks' card in Verify and Review; null when none is.</summary>
    public PieceCard? SessionCard => Box.Piece.StageSession(Column is KanbanColumn.Verify or KanbanColumn.Review);

    /// <summary>"⧉ its session's card", "No session running", or empty for a card in Done.</summary>
    public string SessionText => Column == KanbanColumn.Done
        ? string.Empty
        : SessionCard is { } card ? $"⧉ {card.Title}" : "No session running";

    /// <summary>Whether its session line shows.</summary>
    public bool HasSessionText => SessionText.Length > 0;

    /// <summary>Whether a session is doing its stage now: its session line is then strong, and Focus shows.</summary>
    public bool HasSession => SessionCard is not null;

    /// <summary>Whether Focus can bring that session's tab forward.</summary>
    public bool HasFocus => _focusCard is not null && SessionCard is not null;

    /// <summary>Brings forward the tab of the session doing its stage.</summary>
    public ICommand FocusCommand { get; }

    /// <summary>What Focus does.</summary>
    public string FocusToolTip => SessionCard is { } card ? $"Bring {card.Title}'s terminal forward" : "No session is running for it";

    /// <summary>Whether its own button shows: the box's primary action, unless Focus already does what it does.</summary>
    public bool ShowsPrimaryAction => Box.HasPrimaryAction
        && !(HasFocus && PrimaryAction?.Label.StartsWith("⧉ Focus", StringComparison.Ordinal) == true);

    /// <summary>How much of it shows: its title line, its face, or its face with its details. Remembered per project.</summary>
    public KanbanCardSize Size
    {
        get => _size;
        set
        {
            if (Take(value))
            {
                _sizeChanged?.Invoke(this);
            }
        }
    }

    /// <summary>Whether it shows its title line only; set, it collapses.</summary>
    public bool IsCollapsed
    {
        get => _size == KanbanCardSize.Collapsed;
        set => Choose(KanbanCardSize.Collapsed, value);
    }

    /// <summary>Whether it shows its face without its details; set, it expands.</summary>
    public bool IsExpanded
    {
        get => _size == KanbanCardSize.Expanded;
        set => Choose(KanbanCardSize.Expanded, value);
    }

    /// <summary>Whether it shows its face and its details; set, it shows them.</summary>
    public bool IsAllDetails
    {
        get => _size == KanbanCardSize.AllDetails;
        set => Choose(KanbanCardSize.AllDetails, value);
    }

    /// <summary>Whether its face shows: not collapsed.</summary>
    public bool ShowsFace => _size != KanbanCardSize.Collapsed;

    /// <summary>Whether its details show.</summary>
    public bool ShowsDetails => _size == KanbanCardSize.AllDetails;

    /// <summary>Space on the card: Collapsed, then Expanded, then All details, then Collapsed again.</summary>
    public ICommand NextSizeCommand { get; }

    /// <summary>The switch's Collapsed button, said.</summary>
    public string CollapseToolTip => $"Collapsed: {Title}'s title line only";

    /// <summary>The switch's Expanded button, said.</summary>
    public string ExpandToolTip => $"Expanded: {Title}'s card, without its details";

    /// <summary>The switch's All details button, said.</summary>
    public string AllDetailsToolTip => $"All details: {Title}'s card with its objective, stages, what it is doing and who it waits on";

    /// <summary>"Objective 4.20 Title", or that no project file lists it.</summary>
    public string ObjectiveText => Box.Piece.ObjectiveNumber is { } number
        ? $"Objective {number} {Box.Piece.ObjectiveTitle}"
        : "No objective: no project file lists it";

    /// <summary>Its stages, each with its state's mark, in pipeline order.</summary>
    public IReadOnlyList<string> StageLabels => [.. Box.Stages.Select(stage => stage.Label)];

    /// <summary>"Now: running the full suite", what its session last said it is doing; empty when it has said nothing.</summary>
    public string NowText => Box.Piece.NowAt is { Doing.Length: > 0 } now ? $"Now: {now.Doing}" : string.Empty;

    /// <summary>Whether its now line shows.</summary>
    public bool HasNow => NowText.Length > 0;

    /// <summary>"Waits on: …", who acts next.</summary>
    public string WaitsText => $"Waits on: {Box.WhoActs}";

    /// <summary>Opens its project's tab with the piece selected (AC 3).</summary>
    public ICommand OpenCommand { get; }

    /// <summary>What a screen reader says (AC 24): "title, state word, in column, project".</summary>
    public string AutomationName => $"{Title}, {Box.Status.Word}, in {KanbanColumns.Name(Column)}, {ProjectTitle}";

    /// <summary>
    /// Takes a new drawing of the same piece, keeping this card on screen; it redraws only when its box, column or links
    /// changed.
    /// </summary>
    internal void Refresh(KanbanCardViewModel next)
    {
        bool changed = !ReferenceEquals(Box, next.Box) || next.Box.Version != _drawnVersion || Column != next.Column
                       || ProjectTitle != next.ProjectTitle || !Links.ShowsSameAs(next.Links);
        Box = next.Box;
        Column = next.Column;
        ProjectTitle = next.ProjectTitle;
        Links = next.Links;
        _drawnVersion = Box.Version;

        if (changed)
        {
            Raise(string.Empty);
        }
    }

    /// <summary>Takes a size without reporting it, for a change made to every card at once; true when it changed.</summary>
    internal bool Take(KanbanCardSize size)
    {
        if (!Set(ref _size, size, nameof(Size)))
        {
            return false;
        }

        Raise(nameof(IsCollapsed));
        Raise(nameof(IsExpanded));
        Raise(nameof(IsAllDetails));
        Raise(nameof(ShowsFace));
        Raise(nameof(ShowsDetails));
        return true;
    }

    private void Choose(KanbanCardSize size, bool chosen)
    {
        if (chosen)
        {
            Size = size;
        }
        else
        {
            Raise(nameof(IsCollapsed));
            Raise(nameof(IsExpanded));
            Raise(nameof(IsAllDetails));
        }
    }

    private void Focus()
    {
        if (_focusCard is not null && SessionCard is { } card)
        {
            _focusCard(card.Key);
        }
    }
}
