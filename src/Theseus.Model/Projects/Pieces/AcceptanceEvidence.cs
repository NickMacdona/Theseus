using System.Text.RegularExpressions;

namespace Theseus.Model.Projects;

/// <summary>
/// The ticked criteria of an objective whose evidence records a piece's report as accepted, such as
/// <c>Evidence: worktree-per-repo REPORT.md, accepted 2026-11-25</c>: how acceptance was kept before links recorded it.
/// </summary>
/// <param name="Objective">The objective; null names nothing.</param>
public sealed record AcceptanceEvidence(ProjectObjective? Objective)
{
    private const string Report = "REPORT.md";

    /// <summary>Whether a ticked criterion names the piece's slug with its report.</summary>
    /// <param name="slug">The piece's slug, as its row in project.md gives it.</param>
    public bool Names(string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);

        if (Objective is null || slug.Length == 0)
        {
            return false;
        }

        Regex named = new Regex($@"(?<![\w-]){Regex.Escape(slug)}(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        return Objective.Criteria.Any(criterion => criterion is { IsTicked: true, Evidence: { } evidence }
                                                   && evidence.Contains(Report, StringComparison.OrdinalIgnoreCase)
                                                   && named.IsMatch(evidence));
    }
}
