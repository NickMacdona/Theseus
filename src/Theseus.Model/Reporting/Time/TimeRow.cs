namespace Theseus.Model.Reporting.Time;

/// <summary>One row of the Summary: a group at its level, a subtotal of the rows under it, or the total.</summary>
/// <param name="Level">0 for a top-level group; the total is -1.</param>
/// <param name="Path">The labels of this row and its parents, outermost first.</param>
/// <param name="Cells">The figures, one per measure shown.</param>
/// <param name="Facts">The intervals beneath it, which drill-down, worklog text and Export selected act on.</param>
public sealed record TimeRow(int Level, IReadOnlyList<string> Path, IReadOnlyDictionary<TimeMeasure, TimeCell> Cells, IReadOnlyList<TimeFact> Facts)
{
    /// <summary>What the row is called.</summary>
    public string Label => Path.Count == 0 ? TimeLabels.Total : Path[^1];

    /// <summary>Whether it is the total.</summary>
    public bool IsTotal => Level < 0;

    /// <summary>Whether rows sit under it.</summary>
    public bool HasChildren { get; init; }

    /// <summary>The ledger runs beneath it.</summary>
    public IReadOnlyList<RunFact> Runs { get; init; } = [];

    /// <summary>A figure, or blank when it is not shown.</summary>
    public TimeCell this[TimeMeasure measure] => Cells.GetValueOrDefault(measure) ?? TimeCell.Blank;
}
