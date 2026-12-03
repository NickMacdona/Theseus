using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// What a project view shows of its boxes: the states the legend's chips filter to, the boxes the board's search
/// matches, and the objective highlighted.
/// </summary>
internal sealed class ProjectViewFilter
{
    private readonly ProjectViewModel _view;
    private readonly ProjectViewPosition _position;
    private IReadOnlySet<string> _waitingPieces = new HashSet<string>();
    private int _waitsWithNoBox;

    public ProjectViewFilter(ProjectViewModel view, ProjectViewPosition position)
    {
        _view = view;
        _position = position;
    }

    /// <summary>How many waits name no box, said beside the filter.</summary>
    public int WaitsWithNoBox => _waitsWithNoBox;

    /// <summary>Reads which boxes the waits concern, after the waits or boxes change.</summary>
    public void ReadWaits()
    {
        _waitingPieces = _view.AllNodes.Where(node => _view.Waits.Any(wait => Concerns(wait.Item, node)))
            .Select(node => node.Name).ToHashSet(StringComparer.Ordinal);
        _waitsWithNoBox = _view.Waits.Count(wait => !_view.AllNodes.Any(node => Concerns(wait.Item, node)));
    }

    /// <summary>Shows only the boxes in a state, or adds it with Ctrl; the same chip again shows everything.</summary>
    public void Toggle(StageNodeState state, bool add)
    {
        HashSet<StageNodeState> filter = _position.Filter;

        if (add)
        {
            if (!filter.Remove(state))
            {
                filter.Add(state);
            }
        }
        else
        {
            _position.Filter = filter.Count == 1 && filter.Contains(state) ? [] : [state];
        }

        Apply();
    }

    /// <summary>Shows everything again.</summary>
    public void Clear()
    {
        _position.Filter = [];
        Apply();
    }

    /// <summary>Shows and hides the boxes and headings as the filter says.</summary>
    public void Apply()
    {
        HashSet<StageNodeState> filter = _position.Filter;

        foreach (PieceNodeViewModel node in _view.AllNodes)
        {
            node.IsShown = filter.Count == 0 || InFilter(node);
        }

        // A heading counts and names only what the filter shows, and opens, unremembered, so the match is not behind it.
        foreach (RoundStateGroupViewModel group in _view.StateGroups)
        {
            group.ShowFiltered(opens: filter.Count > 0);
        }

        foreach (RoundViewModel round in _view.Rounds)
        {
            round.IsShown = round.Boxes.Any(box => box.IsShown);
        }

        foreach (ObjectiveHeadingViewModel objective in _view.AllObjectives)
        {
            objective.IsShown = filter.Count == 0 || objective.Pieces.Any(node => node.IsShown)
                                || filter.Contains(StageNodeState.WaitingOnYou) && objective.HasWaits;
            objective.IsOpen |= filter.Count > 0 && objective.IsShown;
        }

        foreach (PhaseHeadingViewModel phase in _view.Phases)
        {
            phase.IsShown = filter.Count == 0 || phase.Objectives.Any(objective => objective.IsShown);
            phase.IsOpen |= filter.Count > 0 && phase.IsShown;
        }

        _view.FilterApplied();
    }

    // A wait concerns a box it names, or the current box of the card it concerns. One naming only an objective, such as
    // a criterion waiting outside Theseus, concerns no box: every done piece of that objective is not waiting on him.
    public bool Concerns(WaitItem wait, PieceNodeViewModel node) =>
        wait.Pieces.Contains(node.Name, StringComparer.Ordinal)
        || (node.Piece.IsCurrentPiece && wait.CardKey is { } card && string.Equals(card, node.Piece.CardKey, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Waiting on you" counts the items of Waits for you, so it shows the boxes they concern as well as those in that state.</summary>
    public bool InFilter(PieceNodeViewModel node) =>
        _position.Filter.Contains(node.State) || _position.Filter.Contains(StageNodeState.WaitingOnYou) && _waitingPieces.Contains(node.Name);

    /// <summary>Highlights the boxes the board's search matches, and the lines of Waits for you whose card matches.</summary>
    public void ShowSearch(Func<PieceNodeViewModel, bool>? matches, Func<string, bool>? cardMatches)
    {
        _position.SearchHits = matches is null ? [] : [.. _view.AllNodes.Where(matches)];
        Highlight(_position.HighlightedObjective);

        foreach (WaitItemViewModel line in _view.Waits.Concat(_view.OtherWaits).Concat(_view.AllObjectives.SelectMany(heading => heading.Waits)))
        {
            line.IsSearchHit = matches is not null && cardMatches is not null && line.Item.CardKey is { } key && cardMatches(key);
        }
    }

    /// <summary>Highlights an objective's boxes and chip, with the search's boxes; null highlights the search's only.</summary>
    public void Highlight(string? number)
    {
        _position.HighlightedObjective = number;

        foreach (PieceNodeViewModel node in _view.AllNodes)
        {
            node.IsHighlighted = (number is not null && node.Piece.ObjectiveNumber == number) || _position.SearchHits.Contains(node);
        }

        foreach (RoundObjectiveViewModel chip in _view.Rounds.SelectMany(round => round.Objectives))
        {
            chip.IsHighlighted = number is not null && chip.Objective.Number == number;
        }

        foreach (RoundViewModel round in _view.Rounds)
        {
            round.RaiseHighlight();
        }
    }
}
