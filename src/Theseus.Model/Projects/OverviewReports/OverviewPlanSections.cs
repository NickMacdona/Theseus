namespace Theseus.Model.Projects;

/// <summary>
/// The plan at a glance and the phases and objectives, nested: each objective's criteria as written with their ticks,
/// its workstreams, their reports and what became of each, and each coding step's review and tests.
/// </summary>
public sealed class OverviewPlanSections
{
    private readonly OverviewRequest _request;
    private readonly WorkstreamReports _reports;
    private readonly PlanDiagram _plan;

    /// <summary>Creates the sections for a request, finding reports through the given finder.</summary>
    public OverviewPlanSections(OverviewRequest request, WorkstreamReports reports)
    {
        _request = request ?? throw new ArgumentNullException(nameof(request));
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _plan = new PlanDiagram(request.File);
    }

    /// <summary>The gaps the records leave, found while writing, for the sections that list them.</summary>
    public List<string> Gaps { get; } = [];

    /// <summary>The reports found while writing, for the diagrams they hold.</summary>
    public List<string> Reports { get; } = [];

    /// <summary>Writes the plan at a glance.</summary>
    public void AtAGlance(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "The plan at a glance").Block("The phases, in the order of work, with how many objectives each has met.")
            .Fenced("mermaid", _plan.Phases());

        if (_plan.Current is { } phase && _plan.CurrentObjectives() is { Length: > 0 } objectives)
        {
            text.Block($"The objectives of phase {phase.Number}, the first with an objective not yet met, each with its state.")
                .Fenced("mermaid", objectives);
        }
    }

    /// <summary>Writes the phases and objectives.</summary>
    public void PhasesAndObjectives(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "Phases and objectives");

        foreach (ProjectPhase phase in _request.File.Phases)
        {
            text.Heading(3, $"Phase {phase.Number}: {phase.Name} ({_plan.StateOf(phase)})");

            if (phase.ExitGate.Length > 0)
            {
                text.Block($"**Exit gate:** {phase.ExitGate}");
            }

            if (phase.Objectives.Count == 0)
            {
                text.Block("No objectives yet.");
            }

            foreach (ProjectObjective objective in phase.Objectives)
            {
                Objective(text, objective);
            }
        }
    }

    private void Objective(OverviewMarkdown text, ProjectObjective objective)
    {
        text.Heading(4, $"Objective {objective.Number}: {objective.Title} ({_plan.StateOf(objective)})");
        text.Block(objective.Criteria.Count == 0
            ? "No criteria written yet."
            : $"{objective.TickedCount} of {objective.Criteria.Count} criteria ticked.");

        if (objective.Criteria.Count > 0)
        {
            text.Block(string.Join('\n', objective.Criteria.Select(Criterion)));
        }

        List<IReadOnlyList<string>> rows = [];

        foreach (ProjectWorkstreamRow row in objective.Workstreams)
        {
            PieceOfWork? piece = _request.Pieces.FirstOrDefault(each => string.Equals(each.Name, row.Slug, StringComparison.OrdinalIgnoreCase));
            WorkstreamReport report = _reports.Of(row.Workstream, piece?.RecordsFolder ?? RecordsFolder(row.Slug));
            rows.Add([piece?.Card?.Title ?? row.Workstream, report.Document is { } path ? text.Code(path) : "none", report.State,
                piece is { Checks.HasAny: true } ? piece.Checks.Summary : "none"]);

            if (report.Document is { } found)
            {
                Reports.Add(found);
            }

            if (report.Gap is { } gap)
            {
                Gaps.Add($"Objective {objective.Number}, {piece?.Card?.Title ?? row.Workstream}: {gap}.");
            }
        }

        text.Table(["Workstream", "Report", "Its state", "Review and tests"], rows);
    }

    private string RecordsFolder(string slug) => Path.Combine(_request.Home, WorkstreamArtefacts.WorkFolder, slug);

    private static string Criterion(ProjectCriterion criterion) =>
        $"- [{(criterion.IsTicked ? "x" : " ")}] {criterion.Text}"
        + (criterion.Evidence is { Length: > 0 } evidence ? $"\n  {ProjectCriterion.EvidenceLabel} {evidence}" : string.Empty);
}
