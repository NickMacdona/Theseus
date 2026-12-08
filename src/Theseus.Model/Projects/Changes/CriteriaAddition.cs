namespace Theseus.Model.Projects;

/// <summary>Criteria added to an objective, unticked, with what each waits on.</summary>
/// <param name="Objective">The objective, by number.</param>
/// <param name="Criteria">The criteria.</param>
/// <param name="Waits">What each criterion waits on, in the same order; shorter than the criteria when the rest wait on nothing.</param>
public sealed record CriteriaAddition(string Objective, IReadOnlyList<string> Criteria, IReadOnlyList<CriterionWaiting?> Waits);
