using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>
/// Which reports the user reads before they count: only an objective's finished report, the one filed when every other
/// step of the objective has had its report accepted. A report between steps is Theseus's to accept once that step's
/// review and tests have converged.
/// </summary>
public sealed class ReportGate
{
    /// <summary>Who accepts the report on a link.</summary>
    /// <param name="link">The link the report is on.</param>
    /// <param name="objective">The objective of the reporting card's piece, or null when it is in no project's objective.</param>
    /// <param name="links">Every link, for the other steps' reports.</param>
    /// <param name="isCodingStep">Whether the reporting piece is reviewed and tested by Theseus.</param>
    /// <param name="checksConverged">Whether its last pass of review and tests found nothing to fix.</param>
    public ReportGateKind Of(Link link, ProjectObjective? objective, IReadOnlyList<Link> links, bool isCodingStep, bool checksConverged)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(links);

        if (link.Kind != LinkKind.ReportsBack || !link.IsActive || objective is null || IsFinished(link, objective, links))
        {
            return ReportGateKind.Owner;
        }

        return isCodingStep && !checksConverged ? ReportGateKind.AfterChecks : ReportGateKind.Theseus;
    }

    /// <summary>
    /// Whether a report on this link finishes its objective: every other step of it has had a report accepted on a link
    /// still on the board. A step not yet linked holds the objective open, so an early step's report never finishes it.
    /// </summary>
    public bool IsFinished(Link link, ProjectObjective objective, IReadOnlyList<Link> links)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(objective);
        ArgumentNullException.ThrowIfNull(links);

        return objective.Workstreams
            .Select(row => row.Workstream)
            .Where(step => !Same(step, link.From))
            .All(step => ReportsOf(step, links).Any(other => other.SatisfiedUtc is not null));
    }

    private static IEnumerable<Link> ReportsOf(string step, IReadOnlyList<Link> links) =>
        links.Where(other => other.Kind == LinkKind.ReportsBack && other.IsActive && Same(other.From, step));

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
