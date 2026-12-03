using Theseus.Model.Reporting.Time;

namespace Theseus.App.ViewModels;

/// <summary>
/// One Summary row, as a checklist row (Nigel's rule for lists: ticked rows and a command bar). Ticking a group ticks
/// every row under it, and commands act on the intervals beneath the ticked rows; selecting a row only drives drill-down
/// (SUGGESTIONS.md section 2, added by review).
/// </summary>
public sealed class TimeRowViewModel : ObservableObject
{
    private readonly Action _ticksChanged;
    private bool _isTicked;

    /// <summary>Creates the row.</summary>
    public TimeRowViewModel(TimeRow row, TimeRowViewModel? parent, Action ticksChanged)
    {
        Row = row;
        Parent = parent;
        _ticksChanged = ticksChanged;
        parent?.Children.Add(this);
    }

    /// <summary>The query's row.</summary>
    public TimeRow Row { get; }

    /// <summary>The group it sits under, or null at the top.</summary>
    public TimeRowViewModel? Parent { get; }

    /// <summary>The rows directly under it.</summary>
    public List<TimeRowViewModel> Children { get; } = [];

    /// <summary>What it is called.</summary>
    public string Label => Row.Label;

    /// <summary>How far it is indented, for its level.</summary>
    public System.Windows.Thickness Indent => new(Math.Max(Row.Level, 0) * 20, 0, 0, 0);

    /// <summary>Whether it is the total, which has no tick.</summary>
    public bool IsTotal => Row.IsTotal;

    /// <summary>Whether it can be ticked.</summary>
    public bool IsTickable => !Row.IsTotal;

    /// <summary>What a screen reader says for it: its label and its figures.</summary>
    public string Spoken => string.Join(", ", new[] { Label }.Concat(Row.Cells.Select(cell => $"{TimeMeasures.Heading(cell.Key)} {cell.Value.Text}")));

    /// <summary>A figure, by the measure's name, for a column's binding.</summary>
    public string this[string measure] => Enum.TryParse<TimeMeasure>(measure, out TimeMeasure parsed) ? Row[parsed].Text : string.Empty;

    /// <summary>Whether it is ticked. Ticking or unticking a group does the same to every row under it.</summary>
    public bool IsTicked
    {
        get => _isTicked;
        set
        {
            if (SetQuietly(value))
            {
                _ticksChanged();
            }
        }
    }

    private bool SetQuietly(bool value)
    {
        if (!Set(ref _isTicked, value))
        {
            return false;
        }

        foreach (TimeRowViewModel child in Children)
        {
            child.SetQuietly(value);
        }

        return true;
    }
}
