namespace Theseus.Model.Projects.UseCases;

/// <summary>What accepting an objective's finished report did.</summary>
/// <param name="Ticks">The criteria its <c>Delivers:</c> line named, and what became of each.</param>
/// <param name="NotTicked">How many of the objective's criteria are still not ticked.</param>
/// <param name="IsDone">Whether the objective is marked Done: it has criteria, and every one is ticked.</param>
public sealed record FinishedReportOutcome(DeliveredTicks Ticks, int NotTicked, bool IsDone);
