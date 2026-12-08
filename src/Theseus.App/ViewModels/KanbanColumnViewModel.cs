using System.Windows.Input;
using Theseus.Model.Kanban;

namespace Theseus.App.ViewModels;

/// <summary>
/// One column of the projects kanban (projects-kanban spec AC 8, 11 to 14): its header and count, collapsed or open,
/// resized by its edge and fitted to its content. Every change is remembered through the kanban.
/// </summary>
public sealed class KanbanColumnViewModel : ObservableObject
{
    private readonly Action<KanbanColumnViewModel> _changed;
    private bool _isCollapsed;
    private double _openWidth;
    private int _count;
    private int _shown;
    private bool _isFiltered;

    internal KanbanColumnViewModel(KanbanColumn column, int count, KanbanLayout layout, Action<KanbanColumnViewModel> changed)
    {
        Column = column;
        _count = count;
        _shown = count;
        _isCollapsed = layout.Collapsed.Contains(column);
        _openWidth = layout.WidthOf(column);
        _changed = changed;
        ToggleCommand = new Command(_ => IsCollapsed = !IsCollapsed);
    }

    /// <summary>The column.</summary>
    public KanbanColumn Column { get; }

    /// <summary>Its header, with the other pipelines' names for it.</summary>
    public string Header => KanbanColumns.Header(Column);

    /// <summary>Its short name, on its strip when collapsed.</summary>
    public string Name => KanbanColumns.Name(Column);

    /// <summary>How many cards it holds across the rows shown.</summary>
    public int Count => _count;

    /// <summary>How many of them the filter shows.</summary>
    public int Shown => _shown;

    /// <summary>
    /// Its count as the header writes it: every card's, "2 of 5" while the filter hides some, or "none match the filter"
    /// when it hides them all, so a column the filter empties says why.
    /// </summary>
    public string CountText => !_isFiltered || _shown == _count
        ? _count.ToString(System.Globalization.CultureInfo.CurrentCulture)
        : _shown == 0 ? "none match the filter" : $"{_shown} of {_count}";

    /// <summary>Its icon, in the icon font: at its head, and alone while it is collapsed.</summary>
    public string Glyph => KanbanColumns.Glyph(Column);

    /// <summary>The key of the brush its icon and band are drawn in, from the theme's state colours.</summary>
    public string BrushKey => $"Stage{Column}Brush";

    /// <summary>What the collapsed strip's icon says on hover.</summary>
    public string CollapsedToolTip => $"{Header}: {CountText}. Click to open the column.";

    /// <summary>Whether it is a narrow strip.</summary>
    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            if (Set(ref _isCollapsed, value))
            {
                Raise(nameof(Width));
                Raise(nameof(IsOpen));
                Raise(nameof(AutomationName));
                Raise(nameof(ChevronToolTip));
                _changed(this);
            }
        }
    }

    /// <summary>Whether it is open.</summary>
    public bool IsOpen => !_isCollapsed;

    /// <summary>Its width while open, as last left.</summary>
    public double OpenWidth => _openWidth;

    /// <summary>Its width as drawn: the strip's while collapsed.</summary>
    public double Width => _isCollapsed ? KanbanLayout.CollapsedWidth : _openWidth;

    /// <summary>Collapses or opens it.</summary>
    public ICommand ToggleCommand { get; }

    /// <summary>What the chevron does.</summary>
    public string ChevronToolTip => _isCollapsed ? $"Open the {Name} column" : $"Collapse the {Name} column";

    /// <summary>What a screen reader says (AC 24).</summary>
    public string AutomationName => $"{Header}, {(_isFiltered && _shown != _count ? CountText : $"{_count} {(_count == 1 ? "card" : "cards")}")}"
        + (_isCollapsed ? ", collapsed" : string.Empty);

    /// <summary>Takes its width and whether it is collapsed from a layout, without remembering it: the layout is already kept.</summary>
    internal void Take(KanbanLayout layout)
    {
        _isCollapsed = layout.Collapsed.Contains(Column);
        _openWidth = layout.WidthOf(Column);
        Raise(nameof(OpenWidth));
        Raise(nameof(Width));
        Raise(nameof(IsCollapsed));
        Raise(nameof(IsOpen));
        Raise(nameof(AutomationName));
        Raise(nameof(ChevronToolTip));
    }

    /// <summary>Sets its counts after a redraw or the filter.</summary>
    internal void SetCounts(int count, int shown, bool isFiltered)
    {
        _count = count;
        _shown = shown;
        _isFiltered = isFiltered;
        Raise(nameof(Count));
        Raise(nameof(Shown));
        Raise(nameof(CountText));
        Raise(nameof(CollapsedToolTip));
        Raise(nameof(AutomationName));
    }

    /// <summary>Sets its open width, within the bounds (AC 12), and remembers it; a collapsed column opens at it.</summary>
    public void Resize(double width)
    {
        if (Apply(width))
        {
            _changed(this);
        }
    }

    /// <summary>
    /// Sets its width while its edge is dragged, remembered only by <see cref="EndDrag"/>: a drag moves many times a second,
    /// and each remembering writes the settings file.
    /// </summary>
    public void Drag(double width) => Apply(width);

    /// <summary>Remembers the width a drag left it at.</summary>
    public void EndDrag() => _changed(this);

    private bool Apply(double width)
    {
        double clamped = KanbanLayout.Clamp(width);

        if (clamped == _openWidth && !_isCollapsed)
        {
            return false;
        }

        _openWidth = clamped;
        _isCollapsed = false;
        Raise(nameof(OpenWidth));
        Raise(nameof(Width));
        Raise(nameof(IsCollapsed));
        Raise(nameof(IsOpen));
        Raise(nameof(AutomationName));

        return true;
    }

    /// <summary>Widens or narrows it by this much (Ctrl+Left and Ctrl+Right, AC 23).</summary>
    public void ResizeBy(double delta) => Resize(_openWidth + delta);

    /// <summary>Fits it to its widest card, as measured by the view (AC 13); a column with no card keeps its width.</summary>
    public void Fit(double widestContent)
    {
        if (widestContent > 0)
        {
            Resize(widestContent);
        }
    }
}
