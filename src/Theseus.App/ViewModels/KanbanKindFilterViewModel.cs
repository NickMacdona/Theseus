using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One kind's toggle on the kanban's filter bar, "✱ Bug (3)": on, the kanban shows that kind among the kinds chosen. A
/// kind with no card to show stays on the bar, disabled, so the bar keeps its shape.
/// </summary>
public sealed class KanbanKindFilterViewModel : ObservableObject
{
    private readonly KanbanViewModel _kanban;

    internal KanbanKindFilterViewModel(PieceKind kind, KanbanViewModel kanban)
    {
        Kind = kind;
        _kanban = kanban;
    }

    /// <summary>The kind.</summary>
    public PieceKind Kind { get; }

    /// <summary>Whether the kind is chosen.</summary>
    public bool IsChecked
    {
        get => _kanban.Filter.Kinds.Contains(Kind);
        set => _kanban.Filter = _kanban.Filter.WithKind(Kind, value);
    }

    /// <summary>How many of its cards the button would show, given Running only.</summary>
    public int Count => _kanban.Filter.CountOf(Kind, _kanban.FilterCards);

    /// <summary>Its words: icon, kind and count.</summary>
    public string Label => $"{PieceKinds.Icon(Kind)} {PieceKinds.Word(Kind)} ({Count})";

    /// <summary>Whether it can be pressed: it has cards, or it is on and must be able to go off.</summary>
    public bool IsEnabled => Count > 0 || IsChecked;

    /// <summary>What a screen reader says.</summary>
    public string AutomationName => $"Show {PieceKinds.Word(Kind).ToLowerInvariant()} cards, {Count}";

    /// <summary>What it does, on hover.</summary>
    public string ToolTip => $"{PieceKinds.Word(Kind)}: {PieceKinds.Means(Kind)} Choose several kinds to see them together.";

    internal void Refresh()
    {
        Raise(nameof(IsChecked));
        Raise(nameof(Count));
        Raise(nameof(Label));
        Raise(nameof(IsEnabled));
        Raise(nameof(AutomationName));
    }
}
