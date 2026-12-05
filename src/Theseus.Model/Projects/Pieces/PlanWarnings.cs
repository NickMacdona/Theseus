namespace Theseus.Model.Projects;

/// <summary>
/// Where project.md's state for an objective or a phase disagrees with what Theseus sees, each in a sentence the owner
/// can act on by changing the file or the work.
/// </summary>
public sealed class PlanWarnings
{
    private const string Written = "end its heading with (Done), (Under way), (Next) or (Later)";

    /// <summary>An objective's warnings, given who is working on it now.</summary>
    public IReadOnlyList<string> Of(ProjectObjective objective, IReadOnlyList<string> working)
    {
        ArgumentNullException.ThrowIfNull(objective);
        ArgumentNullException.ThrowIfNull(working);

        if (objective.State is not { } state)
        {
            return [$"project.md gives this objective no state: {Written}."];
        }

        List<string> warnings = [];
        int open = objective.Criteria.Count - objective.TickedCount;

        if (state == PlanState.Done && open > 0)
        {
            warnings.Add($"project.md says Done, but {open} of its {objective.Criteria.Count} criteria {(open == 1 ? "is" : "are")} not ticked.");
        }

        if (state != PlanState.Done && objective.IsDone)
        {
            warnings.Add($"Every criterion is ticked, but project.md says {state.Word}, not Done.");
        }

        if (state != PlanState.UnderWay && working.Count > 0)
        {
            warnings.Add($"project.md says {state.Word}, but {string.Join(" and ", working)} {(working.Count == 1 ? "is" : "are")} working on it.");
        }

        return warnings;
    }

    /// <summary>A phase's warnings, from its objectives' states.</summary>
    public IReadOnlyList<string> Of(ProjectPhase phase)
    {
        ArgumentNullException.ThrowIfNull(phase);

        if (phase.State is not { } state)
        {
            return [$"project.md gives this phase no state: {Written}."];
        }

        List<string> notDone = [.. phase.Objectives.Where(objective => objective.State != PlanState.Done).Select(objective => objective.Number)];
        List<string> underWay = [.. phase.Objectives.Where(objective => objective.State == PlanState.UnderWay).Select(objective => objective.Number)];

        if (state == PlanState.Done && notDone.Count > 0)
        {
            return [$"project.md says Done, but {Listed(notDone)} {(notDone.Count == 1 ? "is" : "are")} not Done."];
        }

        if ((state == PlanState.Next || state == PlanState.Later) && underWay.Count > 0)
        {
            return [$"project.md says {state.Word}, but {Listed(underWay)} {(underWay.Count == 1 ? "is" : "are")} under way."];
        }

        if (state == PlanState.UnderWay && phase.Objectives.Count > 0 && notDone.Count == 0)
        {
            return ["Every objective is Done, but project.md says Under way."];
        }

        return [];
    }

    private static string Listed(IReadOnlyList<string> numbers) => numbers.Count == 1
        ? $"objective {numbers[0]}"
        : $"objectives {string.Join(", ", numbers.Take(numbers.Count - 1))} and {numbers[^1]}";
}
