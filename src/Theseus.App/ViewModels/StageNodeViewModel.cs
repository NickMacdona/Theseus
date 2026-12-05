using System.Windows.Input;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One stage of a piece of work's box (1.1d AC 26 to 30): a chip of the folded strip and a button of the open chain,
/// always with its mark and word so state is never colour alone. Its right-click menu holds Properties, then its own
/// actions.
/// </summary>
public sealed class StageNodeViewModel : ObservableObject
{
    private bool _isSelected;

    internal StageNodeViewModel(StageNode node, int index, Action<StageNodeViewModel> select,
        IReadOnlyList<PieceActionViewModel> actions)
    {
        Node = node;
        IsFirst = index == 0;
        SelectCommand = new Command(_ => select(this));
        MenuItems = [new PieceActionViewModel("Properties", () => select(this), toolTip: "Show this stage's details", isDefault: true), .. actions];
    }

    /// <summary>The stage.</summary>
    public StageNode Node { get; private set; }

    /// <summary>Its name, such as "Implement", a bug's "Fix" or freeform's "Work".</summary>
    public string Name => Node.Name;

    /// <summary>The first three letters of its name, for the folded strip.</summary>
    public string Abbreviation => Name.Length <= 3 ? Name : Name[..3];

    /// <summary>Where it stands.</summary>
    public StageNodeState State => Node.State;

    /// <summary>The state's mark.</summary>
    public string Mark => StageNodeStates.Mark(State);

    /// <summary>The state's word.</summary>
    public string Word => StageNodeStates.Word(State);

    /// <summary>The chain button's first line: the mark and the stage's name.</summary>
    public string Label => $"{Mark} {Name}";

    /// <summary>"Implement: Done", the chip's and the button's tooltip.</summary>
    public string ToolTip => $"{Name}: {Word}";

    /// <summary>
    /// A folded strip's chip: the state's mark before the abbreviation, so state is not shown by colour alone (baseline
    /// E5; checklist G161).
    /// </summary>
    public string ChipText => $"{Mark}{Abbreviation}";

    /// <summary>What UI Automation reads for its chip or button, the name a gate mark beside it has too (W50, E11).</summary>
    public string AutomationName => ToolTip;

    /// <summary>Whether it is the first in its chain, which has no ▶ before it.</summary>
    public bool IsFirst { get; }

    /// <summary>Whether this stage is what the Properties pane shows.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }

    /// <summary>Selects this stage.</summary>
    public ICommand SelectCommand { get; }

    /// <summary>Its right-click menu: Properties (the default), then its actions.</summary>
    public IReadOnlyList<PieceActionViewModel> MenuItems { get; private set; }

    /// <summary>Its right-click menu as drawn: each item with the access key the menu gave it (W26, C9).</summary>
    public IReadOnlyList<MenuEntryViewModel> MenuEntries => MenuAccessKeys.For(MenuItems);

    /// <summary>The piece of work it belongs to; set as the box is built.</summary>
    public PieceNodeViewModel Piece { get; internal set; } = null!;

    /// <summary>Takes what a new reading of the same stage shows, keeping this one on screen; true when anything shown changed.</summary>
    internal bool Refresh(StageNodeViewModel fresh)
    {
        IReadOnlyList<PieceActionViewModel> menu = new KeptList().Of(MenuItems, fresh.MenuItems);
        bool changed = !ReferenceEquals(menu, MenuItems) || Node.State != fresh.Node.State
                       || Node.Reason != fresh.Node.Reason || Node.RecordFile != fresh.Node.RecordFile
                       || !VerifiersOf(Node).SequenceEqual(VerifiersOf(fresh.Node));
        Node = fresh.Node;
        MenuItems = menu;

        if (changed)
        {
            Raise(string.Empty);
        }

        return changed;
    }

    private static IReadOnlyList<string> VerifiersOf(StageNode node) => (node as VerifyStageNode)?.Verifiers ?? [];
}
