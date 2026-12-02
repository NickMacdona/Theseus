using Theseus.Model.Domain;
using Theseus.Model.Stopping;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    /// <summary>
    /// Reconnects what a rebuild replaces: every card tells the shell when it is ticked, and every
    /// row keeps its collapse button.
    /// </summary>
    private void WireLanes()
    {
        foreach (var card in Board.Cards)
        {
            card.SelectionChanged = SelectionMoved;
        }

        foreach (var row in Board.Rows)
        {
            var captured = row;
            captured.ToggleCommand = new RelayCommand(_ => Board.ToggleRow(captured));
        }
    }

    /// <summary>Ticks every card shown: the board's, or the open project view's.</summary>
    public RelayCommand SelectAllCommand { get; }

    /// <summary>Unticks every card.</summary>
    public RelayCommand ClearSelectionCommand { get; }

    /// <summary>Enter or F3 in the search: selects the next match (card-search-and-tags item 6).</summary>
    public RelayCommand NextMatchCommand { get; }

    /// <summary>Shift+F3: selects the match before (item 6).</summary>
    public RelayCommand PreviousMatchCommand { get; }

    /// <summary>Ctrl+Enter: opens the match the keys moved to, its drawer or its project view (item 6).</summary>
    public RelayCommand OpenMatchCommand { get; }

    /// <summary>Include archived, offered when only an archived card matches (item 5).</summary>
    public RelayCommand IncludeArchivedCommand { get; }

    /// <summary>A match the keys moved to, for the window to scroll into view (item 6).</summary>
    public event Action<IBoardCard>? MatchShown;

    private void StepMatch(bool forward)
    {
        if (Board.StepMatch(forward) is { } item)
        {
            MatchShown?.Invoke(item);
        }
    }

    private void OpenMatch()
    {
        switch (Board.CurrentMatch)
        {
            case WorkstreamCardViewModel card:
                ShowCard(card);
                break;
            case ProjectCardViewModel project:
                project.OpenCommand?.Execute(null);
                break;
        }
    }

    /// <summary>
    /// Carries the board's search into a project view (item 7): the boxes <see cref="SearchCarry"/> matches are highlighted
    /// the way a followed objective's are. Null or no search clears it.
    /// </summary>
    private void CarrySearch(ProjectViewModel? view)
    {
        if (view is null)
        {
            return;
        }

        var filter = Board.Search.Filter;

        if (!filter.IsOn)
        {
            view.ShowSearch(null);

            return;
        }

        view.ShowSearch(node => SearchCarry.Matches(node, key => Board.Card(key) is { } card ? Board.IsMatch(card) : null, filter),
            key => Board.Card(key) is { } card && Board.IsMatch(card));
    }

    /// <summary>Ticks what is not ticked and unticks what is.</summary>
    public RelayCommand InvertSelectionCommand { get; }

    /// <summary>Folds every card with no live session down to its title.</summary>
    public ReasonedCommand CollapseInactiveCommand { get; }

    /// <summary>Opens every card again.</summary>
    public ReasonedCommand ExpandAllCommand { get; }

    /// <summary>
    /// View › Make lanes even: every column back to an even share and every row fitting its cards, the keyboard's way to
    /// what dragging the lane edges does (B17, G64).
    /// </summary>
    public ReasonedCommand MakeLanesEvenCommand { get; }

    private void MakeLanesEven()
    {
        foreach (BoardRowViewModel row in Board.Rows)
        {
            Board.ResetRowHeight(row);
        }

        Board.ResetColumnWidths();
    }

    /// <summary>How many cards and project cards are ticked, so the buttons can say what they would act on.</summary>
    public string SelectionSummary => Board.ShownItems.Count(item => item.IsSelected) is var count && count > 0
        ? $"{count} selected"
        : "none selected";

    /// <summary>Properties' tooltip: what it opens, or why not for a project.</summary>
    public string PropertiesToolTip => ProjectSelection.ToolTip(Board, "The selected card's properties");

    /// <summary>Ticks every card with a session running, so the end of the day is Select live, then Stop.</summary>
    public ReasonedCommand SelectLiveCommand { get; }

    /// <summary>Folds every card down to its title, live or not.</summary>
    public RelayCommand FoldAllCommand { get; }

    /// <summary>Opens every folded row and stage.</summary>
    public RelayCommand UnfoldGridCommand { get; }

    /// <summary>Says in the status bar why a drag could not be dropped (1.1d AC 42).</summary>
    public void DropRefused(string reason) => Warn(reason);

    /// <summary>
    /// Ticks every card shown whose session is running, and unticks the rest of them, the last column's
    /// included: a tick the user can see and remove is honest where a silent exclusion is not. A card
    /// behind its project card is not shown, so it is left alone (PR 2 review, item 1).
    /// </summary>
    private void SelectLive()
    {
        Board.SelectLiveShown();
        SelectionMoved();
    }

    private void FoldEvery()
    {
        Board.FoldAll();
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Whether the board fills the main area.</summary>
    public bool IsBoardShown => !IsProjectViewShown;

    // Clearing reaches every card, shown or not; ticking reaches only what is shown (PR 2 review, item 1).
    private void ChooseAll(bool chosen)
    {
        if (chosen)
        {
            Board.ChooseShown(true);
        }
        else
        {
            Board.ClearSelection();
        }

        SelectionMoved();
    }

    /// <summary>Ticks what is not ticked and unticks what is, among the cards shown.</summary>
    private void Invert()
    {
        Board.InvertShown();
        SelectionMoved();
    }

    /// <summary>
    /// Tells the buttons that act on a selection to look again. They are enabled by what is ticked,
    /// and WPF has no way of knowing that a property on a card changes what a command on the shell
    /// can do.
    /// </summary>
    private void SelectionMoved()
    {
        Raise(nameof(SelectionSummary));
        Raise(nameof(PropertiesToolTip));
        Raise(nameof(VerifySelectedToolTip));
        Raise(nameof(VerifySelectedOffReason));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private void ForgetPublished() => _published = null;

    private void PublishSnapshot(Dictionary<WorkstreamCardViewModel, string> handoffs)
    {
        _published = handoffs;

        if (Snapshots is null)
        {
            return;
        }

        var shown = handoffs.Keys.Select(card => card.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Snapshots.Publish(new BoardSnapshot(
            [
                .. handoffs.Keys.Select(card => new BoardSnapshotCard(card.Workstream, handoffs[card],
                    card.Lifecycle, card.IsLive, card.IsInLastStage, card.LastStartedUtc, card.LastRunCrashed)
                {
                    StopLine = card.StopReason?.Line,
                    ProjectOfRole = card.Workstream.Role == WorkstreamRole.ScenarioWriter ? WriterProject(card.Workstream) : null,
                }),
                .. Board.AllWorkstreams().Where(workstream => !shown.Contains(workstream.Key))
                    .Select(workstream => new BoardSnapshotCard(workstream, HandoffPath.For(workstream),
                        SessionLifecycle.NotStarted, false, false, null, false)),
            ],
            _clock.UtcNow));
    }

    /// <summary>
    /// Folds the board down to what is alive, or opens all of it again.
    ///
    /// Collapsing sets every card at once rather than only the inactive ones, so a live card that was
    /// folded before it started is opened by the same press. The board then says exactly one thing:
    /// folded means nothing is running there.
    /// </summary>
    private void Collapse(bool inactiveOnly)
    {
        if (inactiveOnly)
        {
            Board.FoldInactive();
        }
        else
        {
            Board.UnfoldAll();
        }

        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    // With a project open, the main menu's selection commands act on the card of the box selected in the view (Nigel,
    // 2026-11-22: two cards he could not archive from the view).
    private IReadOnlyList<WorkstreamCardViewModel> Chosen() =>
        ProjectView?.Selection switch
        {
            PieceNodeViewModel node when Board.Card(node.Piece.CardKey) is { } card => [card],
            StageNodeViewModel stage when Board.Card(stage.Piece.Piece.CardKey) is { } card => [card],
            _ when ProjectView is not null => [],
            _ => Board.ChosenCards,
        };
}
