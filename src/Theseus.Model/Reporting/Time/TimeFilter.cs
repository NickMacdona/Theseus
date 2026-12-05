using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>What the filter bar narrows the time to (SUGGESTIONS.md section 2).</summary>
/// <param name="Range">The days.</param>
/// <param name="Project">One project by name, <see cref="TimeLabels.NoProject"/> for ad hoc work, or null for all.</param>
/// <param name="Card">One card by key, or null for all.</param>
/// <param name="Kind">One clock, or null for both.</param>
public sealed record TimeFilter(TimeRange Range, string? Project = null, string? Card = null, AttentionKind? Kind = null)
{
    /// <summary>Whether a fact passes.</summary>
    public bool Passes(TimeFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);

        return Range.Contains(fact.Day) && ProjectPasses(fact.Project) && CardPasses(fact.Card) && (Kind is null || fact.Kind == Kind);
    }

    /// <summary>Whether a run passes. Runs are machine time, so the clock filter leaves them in unless it asks for attended only.</summary>
    public bool Passes(RunFact run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return Range.Contains(run.Day) && ProjectPasses(run.Project) && CardPasses(run.Card) && Kind != AttentionKind.Attended;
    }

    /// <summary>Whether a day's open time passes.</summary>
    public bool Passes(OpenTime open)
    {
        ArgumentNullException.ThrowIfNull(open);

        return Range.Contains(open.Day) && ProjectPasses(open.Project) && CardPasses(open.Card);
    }

    private bool ProjectPasses(string? project) =>
        Project is null
        || (Project == TimeLabels.NoProject ? project is null : string.Equals(project, Project, StringComparison.OrdinalIgnoreCase));

    private bool CardPasses(string card) => Card is null || string.Equals(card, Card, StringComparison.OrdinalIgnoreCase);
}
