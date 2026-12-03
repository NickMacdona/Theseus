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
    private bool _isRealised;
    private bool _isShown = true;
    private int _drawnVersion;

    internal KanbanCardViewModel(PieceNodeViewModel box, KanbanColumn column, string projectTitle, KanbanCardLinks links,
        Action open)
    {
        Box = box;
        Column = column;
        ProjectTitle = projectTitle;
        Links = links;
        OpenCommand = new Command(_ => open());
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

    /// <summary>
    /// The verifiers checking it, on its card rather than as cards of their own (2.4d): "✓ verifier: name · state", or
    /// "✓ checked by name" once one has reported; empty with none.
    /// </summary>
    public string VerifierText
    {
        get
        {
            PieceOfWork piece = Box.Piece;

            if (piece.PendingVerifiers.Count > 0)
            {
                return string.Join(Environment.NewLine, piece.PendingVerifiers.Select(verifier =>
                    $"✓ verifier: {verifier.Title} · {(verifier.HasSession ? Theseus.Model.Domain.SessionMark.Of(verifier.Lifecycle) : "not started")}"));
            }

            return piece.CheckReported is { } checker ? $"✓ checked by {checker.Title}" : string.Empty;
        }
    }

    /// <summary>Whether a verifier line shows.</summary>
    public bool HasVerifier => VerifierText.Length > 0;

    /// <summary>Its button: the folded box's primary action (AC 19).</summary>
    public PieceActionViewModel? PrimaryAction => Box.PrimaryAction;

    /// <summary>Its right-click menu: every action of the open box, in the same order (AC 19).</summary>
    public IReadOnlyList<MenuEntryViewModel> MenuEntries => MenuAccessKeys.For(Box.Actions);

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
}
