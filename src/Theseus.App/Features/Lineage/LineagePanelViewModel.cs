using System.Collections.ObjectModel;
using Theseus.App.ViewModels;
using Theseus.Core.Lineage;

namespace Theseus.App.Features.Lineage;

/// <summary>The side panel: every card that was split or came from a split, by descent.</summary>
public sealed class LineagePanelViewModel : ObservableObject
{
    public const string Rule =
        "A fork is told of its own parent's checkpoints only. Nothing is passed further down to forks of forks.";

    private readonly Action<string> _openCard;
    private LineageNodeRow? _selected;
    private string _summary = "No card has been split.";

    public LineagePanelViewModel(Action<string> openCard)
    {
        ArgumentNullException.ThrowIfNull(openCard);

        _openCard = openCard;
    }

    public ObservableCollection<object> Nodes { get; } = [];

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public string Note => Rule;

    public bool HasNodes => Nodes.Count > 0;

    /// <summary>Selecting a card that is still on the board opens its drawer.</summary>
    public object? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value as LineageNodeRow) && _selected is { IsGone: false } row)
            {
                _openCard(row.Key);
            }
        }
    }

    public void Show(IReadOnlyList<LineageNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        InPlace.Update(Nodes, [.. nodes.Select(node => (object)new LineageNodeRow(node))]);

        int roots = nodes.Count(node => node.Depth == 0);
        int forks = nodes.Count - roots;

        Summary = nodes.Count == 0
            ? "No card has been split."
            : $"{(roots == 1 ? "1 card" : $"{roots} cards")} split into {(forks == 1 ? "1 fork" : $"{forks} forks")}.";
        Raise(nameof(HasNodes));
    }
}
