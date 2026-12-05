using System.Globalization;
using System.Windows.Input;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// A phase of project.md as a heading of the view grouped by objectives (1.1d AC 46, 49; Nigel's decision 5,
/// 2026-11-21): "Phase n: name", its exit gate and how many objectives are done, then its objectives. It folds like a
/// branch, and a done phase starts folded. Its menu has Add objective…, adding at the end of this phase.
/// </summary>
public sealed class PhaseHeadingViewModel : ObservableObject, IFoldable
{
    /// <summary>Add objective…'s tooltip, on the heading's menu and in Properties.</summary>
    public const string AddObjectiveToolTip = "Add an objective at the end of this phase in project.md";

    private bool _isOpen;
    private bool _isShown = true;
    private bool _isSelected;

    internal PhaseHeadingViewModel(PhaseGroup group, IReadOnlyList<ObjectiveHeadingViewModel> objectives, bool isOpen,
        Action<IFoldable> toggle, Action<object> select, ProjectViewEdits? edits)
    {
        Group = group;
        Objectives = objectives;
        Rollup = Theseus.Model.Projects.Rollup.Of(group.Phase, [.. objectives.Select(objective => objective.Rollup).OfType<Rollup>()]);
        _isOpen = isOpen;
        ToggleCommand = new Command(_ => toggle(this));
        SelectCommand = new Command(_ => select(this));
        AddObjective = edits?.AddObjective is { } add
            ? new PieceActionViewModel("Add objective…", () => add(group.Phase.Number), toolTip: AddObjectiveToolTip)
            : null;

        List<PieceActionViewModel> menu = new List<PieceActionViewModel>
        {
            new("Properties", () => select(this), toolTip: "Show this phase's details", isDefault: true),
        };

        if (AddObjective is { } action)
        {
            menu.Add(action);
        }

        MenuItems = menu;
    }

    /// <summary>The phase and its objectives.</summary>
    public PhaseGroup Group { get; private set; }

    /// <summary>
    /// The criteria's asks of this phase, held here while it has not started, each with Respond… (git-22 for Nigel,
    /// 2026-11-24: "the band shows what blocks the current phase").
    /// </summary>
    public IReadOnlyList<WaitItemViewModel> Held { get; internal set; } = [];

    /// <summary>"When this phase starts, 12 things wait: 8 for you and 4 on others.", or empty.</summary>
    public string HeldText
    {
        get
        {
            int others = Held.Count(line => line.Item.Who is not null);
            int yours = Held.Count - others;

            return Held.Count == 0
                ? string.Empty
                : $"When this phase starts, {Held.Count} {(Held.Count == 1 ? "thing waits" : "things wait")}: {yours} for you and {others} on others.";
        }
    }

    /// <summary>Whether anything is held here.</summary>
    public bool HasHeld => Held.Count > 0;

    /// <summary>Show in Waits… on the held line: the Waits window, where these are under Later with their answers (1.6b).</summary>
    public System.Windows.Input.ICommand? RespondCommand { get; internal set; }

    /// <summary>Its number, from 0 or 1.</summary>
    public int Number => Group.Phase.Number;

    /// <summary>"Phase 1: Evidence".</summary>
    public string Title => $"Phase {Number.ToString(CultureInfo.InvariantCulture)}: {Group.Phase.Name}";

    /// <summary>"Phase 3: Sound architecture · Under way · 4 of 7 done": the state as project.md writes it.</summary>
    public string Heading => $"{Title} · {Rollup.Word} · {(Group.Objectives.Count == 0 ? "no objectives yet" : $"{Group.ObjectivesDone} of {Group.Objectives.Count} done")}";

    /// <summary>"4 of 7 objectives done", counting what project.md marks Done, or "no objectives yet".</summary>
    public string DoneText => Group.Objectives.Count == 0
        ? "no objectives yet"
        : $"{Group.ObjectivesDone} of {Group.Objectives.Count} objectives done";

    /// <summary>Where project.md and what Theseus sees disagree, each a sentence; empty when they agree.</summary>
    public IReadOnlyList<string> Warnings => Rollup.Warnings;

    /// <summary>Whether there are warnings.</summary>
    public bool HasWarnings => Rollup.HasWarnings;

    /// <summary>"Exit gate: …", or empty when the file gives none.</summary>
    public string ExitGate => Group.Phase.ExitGate.Length == 0 ? string.Empty : $"Exit gate: {Group.Phase.ExitGate}";

    /// <summary>Whether it has an exit gate line.</summary>
    public bool HasExitGate => ExitGate.Length > 0;

    /// <summary>Whether every objective of it is done.</summary>
    public bool IsDone => Group.IsDone;

    /// <summary>Its objectives, in file order.</summary>
    public IReadOnlyList<ObjectiveHeadingViewModel> Objectives { get; private set; }

    /// <summary>Its mark: the state project.md writes, whether anything waits for the owner, and who works on it.</summary>
    public Rollup Rollup { get; private set; }

    /// <summary>Its status bar, in the colour of its written state.</summary>
    public RollupMark BarMark => Rollup.StateMark;

    /// <summary>"◆ Waiting for you · Theseus 1.1e" under its heading, or empty when nothing waits and nobody works on it.</summary>
    public string RollupText => string.Join(" · ", new[] { Rollup.IsWaitingForYou ? "◆ Waiting for you" : string.Empty, Rollup.Who }.Where(part => part.Length > 0));

    /// <summary>Add objective…, or null when the view cannot edit.</summary>
    public PieceActionViewModel? AddObjective { get; private set; }

    /// <summary>Its right-click menu: Properties (the default), then Add objective….</summary>
    public IReadOnlyList<PieceActionViewModel> MenuItems { get; private set; }

    /// <summary>Its right-click menu as drawn: each item with the access key the menu gave it (W26, C9).</summary>
    public IReadOnlyList<MenuEntryViewModel> MenuEntries => MenuAccessKeys.For(MenuItems);

    /// <inheritdoc />
    public string FoldName => PieceFolds.PhaseEntry(Group.Phase.Name);

    /// <summary>A phase starts open unless it is done (AC 46).</summary>
    public bool StartsOpen => !IsDone;

    /// <summary>Whether its objectives show; open to start unless the phase is done.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        internal set
        {
            if (Set(ref _isOpen, value))
            {
                Raise(nameof(Chevron));
                Raise(nameof(ChevronToolTip));
            }
        }
    }

    bool IFoldable.IsOpen
    {
        get => IsOpen;
        set => IsOpen = value;
    }

    /// <summary>The fold chevron, in the icon font (W25).</summary>
    public string Chevron => FoldGlyph.Of(_isOpen);

    /// <summary>What the chevron does.</summary>
    public string ChevronToolTip => _isOpen ? "Fold this phase" : "Show this phase's objectives";

    /// <summary>
    /// Whether it is shown: always without a filter; with one, only while it holds a piece the filter shows, as a round
    /// does in Rounds and work.
    /// </summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => Set(ref _isShown, value);
    }

    /// <summary>Whether it is what the Properties pane shows.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }

    /// <summary>Folds or opens it, and remembers which.</summary>
    public ICommand ToggleCommand { get; }

    /// <summary>Selects it, to show it in Properties.</summary>
    public ICommand SelectCommand { get; }

    /// <summary>Takes what a new reading of the same phase shows, keeping its fold and selection.</summary>
    internal void Refresh(PhaseHeadingViewModel fresh)
    {
        KeptList kept = new KeptList();

        // A phase that becomes done, or done no longer, takes its fold afresh, as the remembered folds and its state say.
        if (IsDone != fresh.IsDone)
        {
            IsOpen = fresh.IsOpen;
        }

        Group = fresh.Group;
        Objectives = kept.Of(Objectives, fresh.Objectives);
        Rollup = fresh.Rollup;
        AddObjective = fresh.AddObjective;
        MenuItems = kept.Of(MenuItems, fresh.MenuItems);
        Held = kept.Of(Held, fresh.Held);
        RespondCommand = fresh.RespondCommand;
        Raise(string.Empty);
    }
}
