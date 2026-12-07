using System.Windows.Input;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One project's row of the kanban (projects-kanban spec AC 4 to 7): a header fixed on the left with its colour, title,
/// waits and counts, which folds the row and opens the project's tab; and a cell per column.
/// </summary>
public sealed class KanbanRowViewModel : ObservableObject
{
    private readonly Action<KanbanRowViewModel> _changed;
    private bool _isFolded;
    private bool _isFiltered;
    private bool _isRealised;

    // A drawn card's height with the gap under it, for the frame an undrawn row stands as.
    private const double CardHeight = 158;

    internal KanbanRowViewModel(KanbanProjectSource source, IReadOnlyList<KanbanCellViewModel> cells, bool isFolded,
        Action<KanbanRowViewModel> changed, Action<string> openProject)
    {
        Source = source;
        Cells = cells;
        _isFolded = isFolded;
        _changed = changed;
        ToggleCommand = new Command(_ => IsFolded = !IsFolded);
        OpenCommand = new Command(_ => openProject(Source.Name), _ => Source.View is not null && Source.PutAway is null, this);

        foreach (KanbanColumnViewModel? column in cells.Select(cell => cell.Column).Distinct())
        {
            column.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(KanbanColumnViewModel.Width))
                {
                    Raise(nameof(CellsWidth));
                    Raise(nameof(EstimatedHeight));
                }
            };
        }
    }

    /// <summary>
    /// Whether its cells are drawn. A row far below the view stands as a frame of about its size until it comes near,
    /// since its cells cost layout time even empty (AC 26); once drawn it stays drawn.
    /// </summary>
    public bool IsRealised
    {
        get => _isRealised;
        set
        {
            if (value && Set(ref _isRealised, true))
            {
                Raise(nameof(ShowsCells));
                Raise(nameof(IsPlaceholder));
            }
        }
    }

    /// <summary>Whether its cells, with their cards, show.</summary>
    public bool ShowsCells => !_isFolded && _isRealised;

    /// <summary>Whether it stands as a frame for now.</summary>
    public bool IsPlaceholder => !_isFolded && !_isRealised;

    /// <summary>The width of its cells together.</summary>
    public double CellsWidth => Cells.Sum(cell => cell.Column.Width);

    /// <summary>About the height of its cells drawn: its fullest open cell's cards.</summary>
    public double EstimatedHeight => 8 + (CardHeight * Cells.Where(cell => cell.Column.IsOpen).Select(cell => cell.Shown).DefaultIfEmpty(0).Max());

    /// <summary>The project as the shell last gave it.</summary>
    public KanbanProjectSource Source { get; private set; }

    /// <summary>The project's name.</summary>
    public string Name => Source.Name;

    /// <summary>Its title.</summary>
    public string Title => Source.Title;

    /// <summary>Its colour mark, or the accent's.</summary>
    public string? ColourHex => Source.ColourHex;

    /// <summary>A cell per column, in column order.</summary>
    public IReadOnlyList<KanbanCellViewModel> Cells { get; }

    /// <summary>"◆ 4 waiting", the count its tab's dot stands for; empty with none (AC 5).</summary>
    public string WaitsText => Source.WaitingCount > 0 ? $"◆ {Source.WaitingCount} waiting" : string.Empty;

    /// <summary>Whether its waits show.</summary>
    public bool HasWaits => Source.WaitingCount > 0;

    /// <summary>"Cards 12 open · 31 done", or why its file does not read (AC 7).</summary>
    public string CountsText => Source.Problem ?? $"Cards {Open} open · {Done} done";

    /// <summary>Its objectives' states in plan order, a segment of the bar each.</summary>
    public IReadOnlyList<PlanState> ObjectiveStates => Source.Objectives.States;

    /// <summary>Whether the bar shows: it has objectives and its file reads.</summary>
    public bool HasObjectives => Source.Problem is null && Source.Objectives.States.Count > 0;

    /// <summary>"Objectives 41 done · 2 under way · 3 next · 1 waits on you"; empty when its file does not read.</summary>
    public string ObjectivesText => Source.Problem is null ? Source.Objectives.Text : string.Empty;

    /// <summary>Every state's count, for the bar's tooltip.</summary>
    public string ObjectivesToolTip => Source.Objectives.ToolTip;

    /// <summary>"Under way: 4.20 Title, 4.21 Title"; empty when none is.</summary>
    public string UnderWayText => Source.Objectives.UnderWayText;

    /// <summary>"closed" or "archived" when shown on request; empty otherwise (AC 4).</summary>
    public string PutAwayText => Source.PutAway ?? string.Empty;

    /// <summary>"none match the filter" when the filter hides every card it has, so the row says why it is empty.</summary>
    public string FilterText => _isFiltered && Cards.Any() && !Cards.Any(card => card.IsShown) ? "none match the filter" : string.Empty;

    /// <summary>Whether it is dimmed: put away, or not readable.</summary>
    public bool IsDimmed => Source.PutAway is not null || Source.View is null;

    /// <summary>Whether its row shows only counts (AC 6).</summary>
    public bool IsFolded
    {
        get => _isFolded;
        set
        {
            if (Set(ref _isFolded, value))
            {
                Raise(nameof(IsUnfolded));
                Raise(nameof(ShowsCells));
                Raise(nameof(IsPlaceholder));
                Raise(nameof(Chevron));
                Raise(nameof(ChevronToolTip));
                Raise(nameof(AutomationName));
                _changed(this);
            }
        }
    }

    /// <summary>Whether its cards show.</summary>
    public bool IsUnfolded => !_isFolded;

    /// <summary>The fold chevron, in the icon font.</summary>
    public string Chevron => FoldGlyph.Of(!_isFolded);

    /// <summary>What the chevron does.</summary>
    public string ChevronToolTip => _isFolded ? $"Unfold {Title}" : $"Fold {Title} to its counts";

    /// <summary>Folds or unfolds it.</summary>
    public ICommand ToggleCommand { get; }

    /// <summary>Opens the project's own tab (AC 3).</summary>
    public ICommand OpenCommand { get; }

    /// <summary>What a screen reader says of its header (AC 24).</summary>
    public string AutomationName => string.Join(", ", new[]
    {
        Title, PutAwayText, HasWaits ? $"{Source.WaitingCount} waiting for you" : string.Empty, ObjectivesText, UnderWayText, CountsText,
        _isFolded ? "folded" : string.Empty,
    }.Where(part => part.Length > 0));

    /// <summary>Every card of the row.</summary>
    public IEnumerable<KanbanCardViewModel> Cards => Cells.SelectMany(cell => cell.Cards);

    /// <summary>Takes the next drawing of the same project, keeping every card still on it, in whichever column it is now.</summary>
    internal void Update(KanbanRowViewModel next)
    {
        Source = next.Source;
        Dictionary<string, KanbanCardViewModel> shown = Cards.GroupBy(card => card.Box.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        for (int index = 0; index < Cells.Count; index++)
        {
            Cells[index].Update(next.Cells[index], shown);
        }

        Raise(nameof(Source));
        Raise(nameof(Title));
        Raise(nameof(ColourHex));
        Raise(nameof(WaitsText));
        Raise(nameof(HasWaits));
        Raise(nameof(CountsText));
        Raise(nameof(ObjectiveStates));
        Raise(nameof(HasObjectives));
        Raise(nameof(ObjectivesText));
        Raise(nameof(ObjectivesToolTip));
        Raise(nameof(UnderWayText));
        Raise(nameof(PutAwayText));
        Raise(nameof(IsDimmed));
        Raise(nameof(ChevronToolTip));
        Raise(nameof(AutomationName));
    }

    /// <summary>Tells the view its words changed after the filter.</summary>
    internal void Refiltered(bool isFiltered)
    {
        _isFiltered = isFiltered;

        foreach (KanbanCellViewModel cell in Cells)
        {
            cell.Refiltered();
        }

        Raise(nameof(FilterText));
        Raise(nameof(EstimatedHeight));
    }

    private int Done => Cells.Where(cell => cell.Column.Column == KanbanColumn.Done).Sum(cell => cell.Cards.Count);

    private int Open => Cards.Count() - Done;
}
