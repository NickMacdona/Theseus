namespace Theseus.Model.Reporting.Time;

/// <summary>
/// What a <see cref="TimeQuery"/> produced: the screen, the CSV, the workbook and Copy are all written from this one
/// object, so they cannot disagree (SUGGESTIONS.md section 2).
/// </summary>
/// <param name="Query">The query that made it.</param>
/// <param name="Rows">Every group row in outline order: a group, then the rows under it.</param>
/// <param name="Total">The total.</param>
/// <param name="Facts">Every interval that passed the filter, for the Detailed tab.</param>
/// <param name="Runs">Every ledger run that passed the filter.</param>
public sealed record TimeTable(TimeQuery Query, IReadOnlyList<TimeRow> Rows, TimeRow Total, IReadOnlyList<TimeFact> Facts, IReadOnlyList<RunFact> Runs)
{
    /// <summary>Whether attended time over this range is labelled not measured.</summary>
    public bool AttendedNotMeasured { get; init; }

    /// <summary>The measures shown, in order.</summary>
    public IReadOnlyList<TimeMeasure> Measures => Query.Measures;

    /// <summary>The grouping, outermost first.</summary>
    public IReadOnlyList<TimeDimension> GroupBy => Query.GroupBy;
}
