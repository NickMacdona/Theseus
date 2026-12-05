namespace Theseus.Model.Projects.UseCases;

/// <summary>What ticking a report's delivered criteria did.</summary>
/// <param name="Ticked">The criteria ticked now, with the report as their evidence.</param>
/// <param name="AlreadyTicked">The criteria it named that were ticked already, left as they were.</param>
/// <param name="NotFound">The criteria it named that project.md does not have, never ticked.</param>
public sealed record DeliveredTicks(
    IReadOnlyList<DeliveredCriterion> Ticked,
    IReadOnlyList<DeliveredCriterion> AlreadyTicked,
    IReadOnlyList<DeliveredCriterion> NotFound);
