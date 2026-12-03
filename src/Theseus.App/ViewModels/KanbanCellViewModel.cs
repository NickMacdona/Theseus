using System.Collections.ObjectModel;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One project's cards in one column (projects-kanban spec AC 20): waiting for you, stuck, busy and holdouts not run
/// first, then the rest in project-file order. It is as wide as its column. A redraw changes only the cards that changed
/// (<see cref="Adopt"/>), so the rest keep what they have drawn.
/// </summary>
public sealed class KanbanCellViewModel : ObservableObject
{
    private static readonly StageNodeState[] First =
        [StageNodeState.WaitingOnYou, StageNodeState.Stuck, StageNodeState.Busy, StageNodeState.HoldoutsNotRun];

    internal KanbanCellViewModel(KanbanColumnViewModel column, IEnumerable<KanbanCardViewModel> cards)
    {
        Column = column;
        Cards = [.. Ordered(cards, card => card.State)];
    }

    /// <summary>The cell's order: the states that need you first, in <see cref="First"/>'s order, then file order.</summary>
    internal static IReadOnlyList<T> Ordered<T>(IEnumerable<T> items, Func<T, StageNodeState> stateOf) =>
        [.. items.Select((item, index) => (Item: item, Index: index))
            .OrderBy(entry => Rank(stateOf(entry.Item))).ThenBy(entry => entry.Index).Select(entry => entry.Item)];

    /// <summary>Its column, whose width and collapse it follows.</summary>
    public KanbanColumnViewModel Column { get; }

    /// <summary>Its cards, in order, those the filter hides among them.</summary>
    public ObservableCollection<KanbanCardViewModel> Cards { get; }

    /// <summary>How many of its cards the filter shows.</summary>
    public int Shown => Cards.Count(card => card.IsShown);

    /// <summary>The count a collapsed column or a folded row shows: of the cards the filter shows; empty with none.</summary>
    public string CountText => Shown == 0 ? string.Empty : Shown.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>What a screen reader says of it.</summary>
    public string AutomationName => $"{Column.Name}, {Shown} {(Shown == 1 ? "card" : "cards")}";

    /// <summary>Takes the next drawing's cards, replacing only those that changed; a card drawn in full stays so.</summary>
    internal void Adopt(KanbanCellViewModel next)
    {
        if (Cards.Select(card => card.Box.Name).SequenceEqual(next.Cards.Select(card => card.Box.Name), StringComparer.Ordinal))
        {
            for (int index = 0; index < Cards.Count; index++)
            {
                if (Cards[index].Signature != next.Cards[index].Signature)
                {
                    next.Cards[index].IsRealised = Cards[index].IsRealised;
                    Cards[index] = next.Cards[index];
                }
            }

            return;
        }

        HashSet<string> drawn = Cards.Where(card => card.IsRealised).Select(card => card.Box.Name).ToHashSet(StringComparer.Ordinal);
        Cards.Clear();

        foreach (KanbanCardViewModel card in next.Cards)
        {
            card.IsRealised = drawn.Contains(card.Box.Name);
            Cards.Add(card);
        }
    }

    /// <summary>Tells the view its counts changed after the filter.</summary>
    internal void Refiltered()
    {
        Raise(nameof(Shown));
        Raise(nameof(CountText));
        Raise(nameof(AutomationName));
    }

    private static int Rank(StageNodeState state) => Array.IndexOf(First, state) is var at and >= 0 ? at : First.Length;
}
