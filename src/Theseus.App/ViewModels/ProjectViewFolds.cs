using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>Folding and opening a project view's boxes and headings, remembered as the owner leaves them.</summary>
internal sealed class ProjectViewFolds
{
    private static readonly StageNodeState[] NeedsAttention =
        [StageNodeState.Busy, StageNodeState.WaitingOnYou, StageNodeState.Stuck, StageNodeState.HoldoutsNotRun];

    private readonly ProjectViewModel _view;
    private readonly ProjectViewPosition _position;

    public ProjectViewFolds(ProjectViewModel view, ProjectViewPosition position)
    {
        _view = view;
        _position = position;
    }

    /// <summary>Every heading, in either grouping.</summary>
    public IEnumerable<IFoldable> Headings =>
        _view.Phases.Cast<IFoldable>().Concat(_view.AllObjectives).Concat(_view.Rounds).Concat(_view.WorkGroups);

    /// <summary>Folds or opens one box or heading, and remembers it.</summary>
    public void Toggle(IFoldable fold)
    {
        fold.IsOpen = !fold.IsOpen;
        _position.RememberFolds(PieceFolds.With(_position.Folds, fold.FoldName, fold.IsOpen));
    }

    /// <summary>Opens or folds every box and heading but the rounds, which keep their own fold.</summary>
    public void SetAll(bool open)
    {
        foreach (IFoldable fold in _view.AllNodes.Cast<IFoldable>().Concat(Headings).Where(fold => fold is not RoundViewModel))
        {
            fold.IsOpen = open;
        }

        _position.RememberFolds([.. PieceFolds.All(open), .. _position.Folds.Where(entry => entry.StartsWith("round:", StringComparison.Ordinal))]);
    }

    // Grouped by objectives, a heading opens when a box under it does. The Flow shows no headings, so there each keeps its
    // state: an entry for each heading not as it starts, since the * they may have followed is dropped.
    public void OpenWhatNeedsAttention()
    {
        foreach (PieceNodeViewModel node in _view.AllNodes)
        {
            node.IsOpen = NeedsAttention.Contains(node.State);
        }

        foreach (RoundViewModel round in _view.Rounds)
        {
            round.IsOpen = round.IsLatest || round.Boxes.Any(box => NeedsAttention.Contains(box.State));
        }

        foreach (RoundWorkGroupViewModel group in _view.WorkGroups)
        {
            group.IsOpen = group.Boxes.Any(box => NeedsAttention.Contains(box.State));
        }

        if (!_view.IsGroupedByObjectives)
        {
            IEnumerable<(string FoldName, bool IsOpen)> headings = Headings.Where(heading => heading.IsOpen != heading.StartsOpen)
                .Select(heading => (heading.FoldName, heading.IsOpen));
            _position.RememberFolds(PieceFolds.Each(_view.AllNodes.Select(node => (node.Name, node.IsOpen)).Concat(headings)));

            return;
        }

        foreach (ObjectiveHeadingViewModel objective in _view.AllObjectives)
        {
            objective.IsOpen = objective.Pieces.Any(piece => piece.IsOpen);
        }

        foreach (PhaseHeadingViewModel phase in _view.Phases)
        {
            phase.IsOpen = phase.Objectives.Any(objective => objective.IsOpen);
        }

        _position.RememberFolds(PieceFolds.Each(_view.AllNodes.Cast<IFoldable>().Concat(Headings).Select(fold => (fold.FoldName, fold.IsOpen))));
    }

    /// <summary>Opens what hides a box: its round, the heading of its state, and its phase and objective.</summary>
    public void Reveal(PieceNodeViewModel node)
    {
        IEnumerable<IFoldable> hiding = new IFoldable?[]
            {
                _view.Rounds.FirstOrDefault(round => round.Boxes.Contains(node)),
                _view.WorkGroups.FirstOrDefault(group => group.Boxes.Contains(node)),
            }
            .OfType<IFoldable>()
            .Concat(_view.Phases.Where(phase => phase.Objectives.Any(objective => objective.Pieces.Contains(node))))
            .Concat(_view.AllObjectives.Where(objective => objective.Pieces.Contains(node)));

        foreach (IFoldable fold in hiding.Where(fold => !fold.IsOpen).ToList())
        {
            Toggle(fold);
        }
    }
}
