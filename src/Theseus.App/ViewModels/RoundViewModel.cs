using System.Globalization;
using System.Windows.Input;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One round of the project view's main area (1.1f C10 to C14): its heading, the change banner before it when the
/// requirements changed, "Set out to meet:" its objectives, and its pieces phase by phase and objective by objective.
/// </summary>
public sealed class RoundViewModel : ObservableObject, IFoldable
{
    private static readonly StageNodeState[] Urgency =
    [
        StageNodeState.Busy, StageNodeState.WaitingOnYou, StageNodeState.Stuck, StageNodeState.HoldoutsNotRun,
        StageNodeState.NotInProject, StageNodeState.ToDo, StageNodeState.HandedOn, StageNodeState.Answered,
    ];

    private bool _isMeetOpen;
    private bool _isOpen;
    private bool _isShown = true;

    /// <summary>
    /// Whether a round is open: its own entry only, else open when it is the latest (C13). Collapse all and Expand all
    /// write the <c>*</c> entry for boxes and headings; a round does not follow it, so the latest round is never hidden by a
    /// Collapse all made before it existed.
    /// </summary>
    internal static bool IsOpenIn(IReadOnlyList<string> folds, int number, bool isLatest) =>
        folds.LastOrDefault(entry => entry.StartsWith($"round:{number}=", StringComparison.Ordinal)) is { } own
            ? own.EndsWith("=open", StringComparison.Ordinal)
            : isLatest;

    internal RoundViewModel(ProjectRound round, ProjectRound? next, bool isLatest, IReadOnlyList<RoundObjectiveViewModel> objectives,
        IReadOnlyList<RoundWorkGroupViewModel> items, IReadOnlyList<PieceNodeViewModel> boxes, bool isOpen, Action<RoundViewModel> toggle)
    {
        Round = round;
        IsLatest = isLatest;
        Objectives = objectives;
        Items = items;
        Boxes = boxes;
        _isOpen = isOpen;
        Dates = $"{Day(round.Began)} – {(isLatest ? "now" : Day(next?.Began))}";
        State = Urgency.FirstOrDefault(state => boxes.Any(box => box.State == state), StageNodeState.Done);
        ToggleCommand = new Command(_ => toggle(this));
    }

    /// <summary>The round.</summary>
    public ProjectRound Round { get; private set; }

    /// <summary>Whether it is the latest round, which opens; earlier ones open folded (C13).</summary>
    public bool IsLatest { get; private set; }

    /// <summary>"Round 2: GUI parity", or "Round 1" for a file with no Rounds table.</summary>
    public string Title => Round.IsImplicit ? "Round 1" : $"Round {Round.Number}: {Round.Name}";

    /// <summary>"18 Nov – 21 Nov", the last "– now".</summary>
    public string Dates { get; private set; }

    /// <summary>The state its chip shows: the most urgent of its pieces'.</summary>
    public StageNodeState State { get; private set; }

    /// <summary>The chip's mark and word.</summary>
    public string StateText => $"{StageNodeStates.Mark(State)} {StageNodeStates.Word(State)}";

    /// <summary>Whether the filter leaves any of its pieces shown.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => Set(ref _isShown, value);
    }

    /// <summary>The one line saying what the round did (C10).</summary>
    public string Line { get; internal set; } = string.Empty;

    /// <summary>The banner before it, or null for the first round (C11).</summary>
    public string? Banner => Round.Number <= 1 || Round.IsImplicit
        ? null
        : $"⟲ The requirements changed, {Day(Round.Began, withYear: true)}, by {Round.By}. {Round.Why}";

    /// <summary>The banner's second line: the objectives the round added or reopened.</summary>
    public string BannerObjectives => Objectives.Count == 0
        ? string.Empty
        : $"Objectives added or reopened: {string.Join(", ", Objectives.Select(objective => objective.Objective.Number))}.";

    /// <summary>Whether a banner shows.</summary>
    public bool HasBanner => Banner is not null;

    /// <summary>The objectives it set out to meet, as the rows of its table (C12; walkthrough row 37).</summary>
    public IReadOnlyList<RoundObjectiveViewModel> Objectives { get; private set; }

    /// <summary>Its pieces under a heading for each objective they serve, in the plan's order.</summary>
    public IReadOnlyList<RoundWorkGroupViewModel> Items { get; private set; }

    /// <summary>Every box in it, depth first.</summary>
    public IReadOnlyList<PieceNodeViewModel> Boxes { get; private set; }

    /// <summary>Whether it is open.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        internal set
        {
            if (Set(ref _isOpen, value))
            {
                Raise(nameof(Chevron));
            }
        }
    }

    bool IFoldable.IsOpen
    {
        get => IsOpen;
        set => IsOpen = value;
    }

    /// <inheritdoc />
    public string FoldName => $"round:{Round.Number}";

    /// <summary>The latest round starts open, earlier ones folded (C13).</summary>
    public bool StartsOpen => IsLatest;

    /// <summary>The fold chevron, in the icon font (W25).</summary>
    public string Chevron => FoldGlyph.Of(_isOpen);

    /// <summary>Folds or opens it.</summary>
    public ICommand ToggleCommand { get; }

    /// <summary>
    /// "Set out to meet" folded to one line, "3 objectives · 11 of 13 criteria met", over the table of them: the free-flowing
    /// list of links and bars was "very busy" (walkthrough row 37). Empty with no objectives.
    /// </summary>
    public string MeetSummary => Objectives.Count == 0
        ? string.Empty
        : $"{Objectives.Count} {(Objectives.Count == 1 ? "objective" : "objectives")} · "
          + $"{Objectives.Sum(each => each.Objective.TickedCount)} of {Objectives.Sum(each => each.Objective.Criteria.Count)} criteria met";

    /// <summary>Whether the table of objectives is shown; folded to <see cref="MeetSummary"/> at first.</summary>
    public bool IsMeetOpen
    {
        get => _isMeetOpen;
        set
        {
            if (Set(ref _isMeetOpen, value))
            {
                Raise(nameof(MeetChevron));
                Raise(nameof(MeetToolTip));
            }
        }
    }

    /// <summary>The table's fold chevron, in the icon font (W25).</summary>
    public string MeetChevron => FoldGlyph.Of(_isMeetOpen);

    /// <summary>
    /// Whether one of its objectives is highlighted, as hovering a box highlights the objective it serves (1.1f I45): shown
    /// on the folded line too, since a folded table hides the row (review of 2e).
    /// </summary>
    public bool HasHighlightedObjective => Objectives.Any(objective => objective.IsHighlighted);

    /// <summary>What the toggle does, as its state is now.</summary>
    public string MeetToolTip => _isMeetOpen ? "Fold the objectives this round set out to meet" : "Show the objectives this round set out to meet";

    internal void RaiseHighlight() => Raise(nameof(HasHighlightedObjective));

    private static string Day(DateOnly? date, bool withYear = false) =>
        date?.ToString(withYear ? "d MMM yyyy" : "d MMM", CultureInfo.InvariantCulture) ?? "?";

    /// <summary>Takes what a new reading of the same round shows, keeping its fold and its table's.</summary>
    internal void Refresh(RoundViewModel fresh)
    {
        KeptList kept = new KeptList();
        Round = fresh.Round;

        // A round that stops or starts being the latest takes its fold afresh, as the remembered folds and its new place say.
        if (IsLatest != fresh.IsLatest)
        {
            IsOpen = fresh.IsOpen;
        }

        IsLatest = fresh.IsLatest;
        Dates = fresh.Dates;
        State = fresh.State;
        Line = fresh.Line;
        Objectives = Objectives.Select(chip => (chip.Text, chip.CriteriaText)).SequenceEqual(fresh.Objectives.Select(chip => (chip.Text, chip.CriteriaText)))
            ? Objectives
            : fresh.Objectives;
        Items = kept.Of(Items, fresh.Items);
        Boxes = kept.Of(Boxes, fresh.Boxes);
        Raise(string.Empty);
    }
}
