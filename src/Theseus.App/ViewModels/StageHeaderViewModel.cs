using System.ComponentModel;
using Theseus.ViewModels.Primitives;

namespace Theseus.App.ViewModels;

/// <summary>
/// The heading of one stage, written once across the top of the board, with the button that folds
/// the stage away in every row. Folded, it still says whether any card in the stage has a session
/// running, so folding a column never hides live work.
/// </summary>
public sealed class StageHeaderViewModel : ObservableObject
{
    private readonly IReadOnlyList<ColumnViewModel> _cells;
    private bool _isCollapsed;
    private double _weight = 1;

    /// <summary>Creates the heading over the stage's cell in each row.</summary>
    public StageHeaderViewModel(string stage, IReadOnlyList<ColumnViewModel> cells)
    {
        Stage = stage;
        _cells = cells;

        foreach (ColumnViewModel cell in cells)
        {
            cell.PropertyChanged += OnCellChanged;
        }
    }

    /// <summary>The stage's name.</summary>
    public string Stage { get; }

    /// <summary>Folds the stage away, or opens it again.</summary>
    public System.Windows.Input.ICommand? ToggleCommand { get; set; }

    /// <summary>Whether the stage is folded in every row. Remembered between runs.</summary>
    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            if (Set(ref _isCollapsed, value))
            {
                foreach (ColumnViewModel cell in _cells)
                {
                    cell.IsCollapsed = value;
                }

                Raise(nameof(Glyph));
                Raise(nameof(ToggleTooltip));
            }
        }
    }

    /// <summary>
    /// This column's share of the width relative to the others, 1 being the even share. Every row's
    /// cell for the column takes the same, so the columns stay lined up.
    /// </summary>
    public double Weight
    {
        get => _weight;
        set
        {
            if (Set(ref _weight, value))
            {
                foreach (ColumnViewModel cell in _cells)
                {
                    cell.Weight = value;
                }
            }
        }
    }

    /// <summary>The chevron: pointing left to fold an open stage, right to open a folded one.</summary>
    public string Glyph => IsCollapsed ? "" : "";

    /// <summary>What the fold button says.</summary>
    public string ToggleTooltip => IsCollapsed ? $"Open {Stage}" : $"Fold {Stage} away in every row";

    /// <summary>How many cards in the stage, across every row, have a session running.</summary>
    public int LiveCount => _cells.Sum(cell => cell.LiveCount);

    /// <summary>How many of the stage's cards, across every row, the board's search matches (item 4).</summary>
    public int MatchCount => _cells.Sum(cell => cell.MatchCount);

    /// <summary>"2 match" while a search matches cards here (item 4), so a fold never hides a match; empty otherwise.</summary>
    public string MatchText => MatchCount == 0 ? string.Empty : $"{MatchCount} match";

    private void OnCellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ColumnViewModel.LiveCount))
        {
            Raise(nameof(LiveCount));
        }
        else if (e.PropertyName == nameof(ColumnViewModel.MatchCount))
        {
            Raise(nameof(MatchCount));
            Raise(nameof(MatchText));
        }
    }
}
