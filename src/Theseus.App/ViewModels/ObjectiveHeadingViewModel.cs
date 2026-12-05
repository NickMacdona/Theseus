using System.Windows.Input;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// An objective as a heading of the view grouped by objectives: its
/// number and title, how many criteria are ticked, the state counts of its pieces of work, and those pieces as the same
/// boxes the Flow shows. It folds like a branch; selecting it puts the objective, its criteria and Rename objective… in
/// Properties. The pieces no project file lists have a heading of their own, with no objective.
/// </summary>
public sealed class ObjectiveHeadingViewModel : ObservableObject, IFoldable
{
    /// <summary>The heading of the pieces no project file lists.</summary>
    public const string UnlistedTitle = "Not in project.md";

    /// <summary>Rename objective…'s tooltip, on the heading's menu and in Properties.</summary>
    public const string EditObjectiveToolTip = "Rename objective: change its title in project.md. Its criteria's wording is changed in project.md itself";

    private bool _isOpen;
    private bool _isShown = true;
    private bool _isSelected;

    internal ObjectiveHeadingViewModel(ObjectiveGroup group, string? phaseTitle, IReadOnlyList<PieceNodeViewModel> pieces,
        bool isOpen, Action<IFoldable> toggle, Action<object> select, ProjectViewEdits? edits, IReadOnlyList<WaitItemViewModel> projectWaits,
        IReadOnlyCollection<string>? ownerNames = null)
    {
        Objective = group.Objective;
        PhaseTitle = phaseTitle;
        Pieces = pieces;
        Summary = ProjectSummary.For(group.Pieces);
        Func<WaitItem, bool> belongs = ObjectiveWaits.Belongs(Objective?.Number, group.Pieces);
        Waits = [.. projectWaits.Where(wait => belongs(wait.Item))];
        Rollup = Objective is { } rolled ? Theseus.Model.Projects.Rollup.Of(rolled, group.Pieces, [.. projectWaits.Select(wait => wait.Item)]) : null;
        _isOpen = isOpen;
        ToggleCommand = new Command(_ => toggle(this));
        SelectCommand = new Command(_ => select(this));
        Criteria = Objective is { } objective ? CriterionViewModel.Of(objective, ownerNames) : [];
        EditObjectiveCommand = Objective is { } edited && edits is not null
            ? new Command(_ => edits.EditObjective(edited))
            : null;

        List<PieceActionViewModel> menu = new List<PieceActionViewModel>
        {
            new("Properties", () => select(this), toolTip: "Show this objective's details", isDefault: true),
        };

        if (EditObjectiveCommand is { } edit)
        {
            menu.Add(new PieceActionViewModel("Rename objective…", () => edit.Execute(null), toolTip: EditObjectiveToolTip));
        }

        MenuItems = menu;
    }

    /// <summary>
    /// The items of Waits for you that belong to this objective, with their buttons: its mark says waiting for you exactly
    /// when there are any (project-view-usability item 6).
    /// </summary>
    public IReadOnlyList<WaitItemViewModel> Waits { get; private set; }

    /// <summary>Whether any item of Waits for you belongs to this objective.</summary>
    public bool HasWaits => Waits.Count > 0;

    /// <summary>The objective, or null for the pieces no project file lists.</summary>
    public ProjectObjective? Objective { get; private set; }

    /// <summary>Its number, such as "1.1", or null.</summary>
    public string? Number => Objective?.Number;

    /// <summary>"1.1 Checks shown on cards", or "Not in project.md".</summary>
    public string Title => Objective is { } objective ? $"{objective.Number} {objective.Title}" : UnlistedTitle;

    /// <summary>"3.5 The layers exist · Under way": the state as project.md writes it; the title alone with no objective.</summary>
    public string Heading => Rollup is { } rollup ? $"{Title} · {rollup.Word}" : Title;

    /// <summary>Where project.md and what Theseus sees disagree, each a sentence; empty when they agree.</summary>
    public IReadOnlyList<string> Warnings => Rollup?.Warnings ?? [];

    /// <summary>Whether there are warnings.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>"Phase 1: Evidence", the phase it is under, or null.</summary>
    public string? PhaseTitle { get; private set; }

    /// <summary>
    /// "6 of 8 criteria met": what the count counts, said, since "6/8" beside a waiting mark read as six of eight things
    /// waiting; empty with no objective.
    /// </summary>
    public string CriteriaText => Objective is { } objective ? $"{objective.TickedCount} of {objective.Criteria.Count} criteria met" : string.Empty;

    /// <summary>
    /// The count as the button that lists the criteria, beside <see cref="Chevron"/>, which shows whether they are listed:
    /// that opening the objective listed them "wasn't obvious" (walkthrough row 20). Empty with no criteria.
    /// </summary>
    public string CriteriaToggleText => Objective is { Criteria.Count: > 0 } ? CriteriaText : string.Empty;

    /// <summary>Whether its criteria are listed under it: while it is open and has any (item 6).</summary>
    public bool ShowsCriteria => _isOpen && Criteria.Count > 0;

    /// <summary>"0 of 6 criteria ticked", or what the heading of unlisted pieces holds.</summary>
    public string CriteriaToolTip => Objective is { } objective
        ? $"{objective.TickedCount} of {objective.Criteria.Count} criteria ticked"
        : "Linked into the project by a hand-over, but listed in no project file";

    /// <summary>Its pieces of work, counted as the summary counts them.</summary>
    public ProjectSummary Summary { get; private set; }

    /// <summary>
    /// The summary's chips for its pieces, zeros left out (AC 46), "waiting on you" counting its items of Waits for you.
    /// </summary>
    public IReadOnlyList<StateCountViewModel> Counts => StateCountViewModel.For(Summary, zeros: false, Waits.Count);

    /// <summary>Its pieces of work, in file order, as the Flow's boxes.</summary>
    public IReadOnlyList<PieceNodeViewModel> Pieces { get; private set; }

    /// <summary>Its rolled-up mark, shown even when folded; null for the heading of unlisted pieces.</summary>
    public Rollup? Rollup { get; private set; }

    /// <summary>Its status bar: waiting for you when something here does, otherwise its written state.</summary>
    public RollupMark BarMark => Rollup?.Mark ?? RollupMark.NoState;

    /// <summary>Whether its row takes the faint attention tint: something under it waits for you.</summary>
    public bool IsTinted => Rollup?.IsWaitingForYou == true;

    /// <summary>"◆ Waiting for you · Theseus 1.1g", or empty when nothing waits and nobody works on it.</summary>
    public string RollupText => Rollup is { } rollup
        ? string.Join(" · ", new[] { rollup.IsWaitingForYou ? "◆ Waiting for you" : string.Empty, rollup.Who }.Where(part => part.Length > 0))
        : string.Empty;

    /// <summary>Whether nothing works on it yet, when it says "No work started yet".</summary>
    public bool IsEmpty => Pieces.Count == 0;

    /// <summary>Whether its branch of boxes shows: open, with pieces.</summary>
    public bool ShowsPieces => _isOpen && Pieces.Count > 0;

    /// <summary>Its criteria, ticked in the project file, for Properties.</summary>
    public IReadOnlyList<CriterionViewModel> Criteria { get; private set; }

    /// <summary>Rename objective…, or null when the view cannot edit or there is no objective.</summary>
    public ICommand? EditObjectiveCommand { get; private set; }

    /// <summary>Its right-click menu: Properties (the default), then Rename objective….</summary>
    public IReadOnlyList<PieceActionViewModel> MenuItems { get; private set; }

    /// <summary>Its right-click menu as drawn: each item with the access key the menu gave it (W26, C9).</summary>
    public IReadOnlyList<MenuEntryViewModel> MenuEntries => MenuAccessKeys.For(MenuItems);

    /// <inheritdoc />
    public string FoldName => Objective is { } objective ? PieceFolds.ObjectiveEntry(objective.Title) : PieceFolds.UnlistedEntry;

    /// <summary>An objective starts open unless project.md marks it Done.</summary>
    public bool StartsOpen => Objective?.IsMarkedDone != true;

    /// <summary>Whether its pieces show; open to start.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        internal set
        {
            if (Set(ref _isOpen, value))
            {
                Raise(nameof(Chevron));
                Raise(nameof(ChevronToolTip));
                Raise(nameof(ShowsPieces));
                Raise(nameof(ShowsCriteria));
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
    public string ChevronToolTip => _isOpen ? "Fold this objective" : "Show this objective's criteria and pieces of work";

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

    /// <summary>Takes what a new reading of the same objective shows, keeping its fold and selection.</summary>
    internal void Refresh(ObjectiveHeadingViewModel fresh)
    {
        KeptList kept = new KeptList();
        Criteria = SameCriteria(fresh) ? Criteria : fresh.Criteria;
        Objective = fresh.Objective;
        PhaseTitle = fresh.PhaseTitle;
        Summary = fresh.Summary;
        Pieces = kept.Of(Pieces, fresh.Pieces);
        Waits = kept.Of(Waits, fresh.Waits);
        Rollup = fresh.Rollup;
        EditObjectiveCommand = fresh.EditObjectiveCommand;
        MenuItems = kept.Of(MenuItems, fresh.MenuItems);
        Raise(string.Empty);
    }

    // A kept tick box ticks the line it was made for, so it is kept only while every criterion is on the same line as shown.
    private bool SameCriteria(ObjectiveHeadingViewModel fresh) =>
        (Objective?.Criteria ?? []).Select(criterion => (criterion.Text, criterion.IsTicked, criterion.Line))
            .SequenceEqual((fresh.Objective?.Criteria ?? []).Select(criterion => (criterion.Text, criterion.IsTicked, criterion.Line)))
        && Criteria.Select(criterion => criterion.Waiting).SequenceEqual(fresh.Criteria.Select(criterion => criterion.Waiting));
}
