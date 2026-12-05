using Theseus.Model.Reporting.Time;

namespace Theseus.App.ViewModels;

/// <summary>One interval on the Detailed tab, a row of a flat checklist (SUGGESTIONS.md section 2).</summary>
public sealed class TimeDetailRowViewModel : ObservableObject
{
    private readonly Action _ticksChanged;
    private readonly IReadOnlyList<string> _cells;
    private bool _isTicked;

    /// <summary>Creates the row.</summary>
    public TimeDetailRowViewModel(TimeFact fact, Action ticksChanged)
    {
        Fact = fact;
        _ticksChanged = ticksChanged;
        _cells = TimeColumns.DetailCells(fact);
    }

    /// <summary>The interval.</summary>
    public TimeFact Fact { get; }

    /// <summary>When it began.</summary>
    public string Start => _cells[0];

    /// <summary>When it ended.</summary>
    public string End => _cells[1];

    /// <summary>How long, in minutes, for sorting.</summary>
    public double Minutes => Fact.Hours * 60;

    /// <summary>How long, as shown.</summary>
    public string MinutesText => _cells[2];

    /// <summary>Attended or machine.</summary>
    public string Clock => _cells[3];

    /// <summary>The day.</summary>
    public string Day => _cells[4];

    /// <summary>The project.</summary>
    public string Project => _cells[5];

    /// <summary>The card.</summary>
    public string Card => _cells[6];

    /// <summary>The work item.</summary>
    public string WorkItem => _cells[7];

    /// <summary>The stage.</summary>
    public string Stage => _cells[8];

    /// <summary>The Jira issue.</summary>
    public string Issue => _cells[9];

    /// <summary>Recorded or inferred.</summary>
    public string Filed => _cells[10];

    /// <summary>What a screen reader says for it.</summary>
    public string Spoken => $"{Card}, {Clock}, {MinutesText} minutes from {Start}, {Issue}";

    /// <summary>Whether any column holds the text searched for.</summary>
    public bool Matches(string search) =>
        string.IsNullOrWhiteSpace(search) || _cells.Any(cell => cell.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether it is ticked.</summary>
    public bool IsTicked
    {
        get => _isTicked;
        set
        {
            if (Set(ref _isTicked, value))
            {
                _ticksChanged();
            }
        }
    }
}
