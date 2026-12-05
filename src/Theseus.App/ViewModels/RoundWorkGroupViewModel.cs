using System.Windows.Input;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// A round's pieces serving one objective, under a heading that folds: the round's work reads phase by phase and
/// objective by objective, top to bottom, as the plan does. The first group of each phase carries the phase's title.
/// </summary>
public sealed class RoundWorkGroupViewModel : ObservableObject, IFoldable
{
    private bool _isOpen;
    private bool _isShown = true;

    internal RoundWorkGroupViewModel(int round, ProjectObjective? objective, string? phaseTitle, bool startsPhase,
        IReadOnlyList<PieceNodeViewModel> boxes, bool isOpen, Action<RoundWorkGroupViewModel> toggle)
    {
        Objective = objective;
        PhaseTitle = phaseTitle ?? string.Empty;
        StartsPhase = startsPhase && phaseTitle is not null;
        Boxes = boxes;
        FoldName = Entry(round, objective?.Number);
        _isOpen = isOpen;
        ToggleCommand = new Command(_ => toggle(this));
    }

    /// <summary>The fold's entry for a round's objective; null for the pieces no project file lists.</summary>
    public static string Entry(int round, string? objective) => $"work:{round}:{objective ?? "unlisted"}";

    /// <summary>The objective its boxes serve, or null for the pieces no project file lists.</summary>
    public ProjectObjective? Objective { get; private set; }

    /// <summary>"Phase 3: Sound architecture", the phase its objective is in; empty with no objective.</summary>
    public string PhaseTitle { get; private set; }

    /// <summary>Whether it is the round's first group in its phase, and shows the phase's title above it.</summary>
    public bool StartsPhase { get; private set; }

    /// <summary>Its boxes, in the round's order.</summary>
    public IReadOnlyList<PieceNodeViewModel> Boxes { get; private set; }

    /// <inheritdoc />
    public string FoldName { get; }

    /// <summary>"3.5 The layers exist · Under way", or "Not in project.md".</summary>
    public string Text => Objective is { } objective
        ? $"{objective.Number} {objective.Title}{(objective.State is { } state ? $" · {state.Word}" : string.Empty)}"
        : ObjectiveHeadingViewModel.UnlistedTitle;

    /// <summary>The heading's fold chevron, in the icon font (W25).</summary>
    public string Chevron => FoldGlyph.Of(_isOpen);

    /// <summary>What the heading does.</summary>
    public string ChevronToolTip => _isOpen ? $"Fold {Text}" : $"Show {Text}";

    /// <summary>The titles of what the filter shows, in order, shown while it is folded.</summary>
    public string Titles => string.Join(" · ", Boxes.Where(box => box.IsShown).Select(box => box.Title));

    /// <summary>An objective project.md marks Done starts folded; the rest start open.</summary>
    public bool StartsOpen => Objective?.IsMarkedDone != true;

    /// <summary>Follows the filter: shown while any box is; opened when asked, which is not remembered.</summary>
    internal void ShowFiltered(bool opens)
    {
        IsShown = Boxes.Any(box => box.IsShown);

        if (opens && IsShown)
        {
            IsOpen = true;
        }

        Raise(nameof(Titles));
    }

    /// <summary>Whether its boxes are shown.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        internal set
        {
            if (Set(ref _isOpen, value))
            {
                Raise(nameof(Chevron));
                Raise(nameof(ChevronToolTip));
                Raise(nameof(IsFolded));
            }
        }
    }

    bool IFoldable.IsOpen
    {
        get => IsOpen;
        set => IsOpen = value;
    }

    /// <summary>Whether only its heading shows.</summary>
    public bool IsFolded => !_isOpen;

    /// <summary>Whether the filter leaves any of its boxes shown.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => Set(ref _isShown, value);
    }

    /// <summary>Opens or folds it.</summary>
    public ICommand ToggleCommand { get; }

    /// <summary>Takes what a new reading puts under this heading, keeping its fold.</summary>
    internal void Refresh(RoundWorkGroupViewModel fresh)
    {
        Objective = fresh.Objective;
        PhaseTitle = fresh.PhaseTitle;
        StartsPhase = fresh.StartsPhase;
        Boxes = new KeptList().Of(Boxes, fresh.Boxes);
        Raise(string.Empty);
    }
}
