using System.Globalization;
using Theseus.Model.Projects;

namespace Theseus.Model.Kanban;

/// <summary>
/// Where a project's objectives stand, for its row on All projects: each objective's state as project.md writes it, in
/// plan order, how many wait on the owner, and the ones under way by name.
/// </summary>
/// <param name="States">Each objective's state, in plan order.</param>
/// <param name="WaitingOnOwner">How many objectives have something in Waits for you.</param>
/// <param name="UnderWay">The objectives under way, as "4.20 Title".</param>
public sealed record ObjectiveTally(IReadOnlyList<PlanState> States, int WaitingOnOwner, IReadOnlyList<string> UnderWay)
{
    private const int UnderWayNamed = 2;

    /// <summary>A project with no objectives.</summary>
    public static ObjectiveTally None { get; } = new([], 0, []);

    /// <summary>
    /// The tally of a project file. An objective that writes no state is Done when every criterion is ticked, else Next.
    /// It waits on the owner when a wait names it, or names one of its pieces.
    /// </summary>
    public ObjectiveTally(ProjectFile file, IReadOnlyList<WaitItem> waits)
        : this(
            [.. file.Objectives.Select(StateOf)],
            file.Objectives.Count(objective => waits.Any(wait => Concerns(wait, objective))),
            [.. file.Objectives.Where(objective => StateOf(objective) == PlanState.UnderWay).Select(objective => $"{objective.Number} {objective.Title}")])
    {
    }

    /// <summary>How many objectives are in a state.</summary>
    public int Count(PlanState state) => States.Count(each => each == state);

    /// <summary>"Objectives 41 done · 2 under way · 3 next · 1 waits on you", leaving out what is none; Later is in the tooltip.</summary>
    public string Text
    {
        get
        {
            if (States.Count == 0)
            {
                return "No objectives yet";
            }

            IEnumerable<string> parts = new[] { PlanState.Done, PlanState.UnderWay, PlanState.Next }
                .Where(state => Count(state) > 0)
                .Select(state => $"{Count(state).ToString(CultureInfo.CurrentCulture)} {state.Word.ToLowerInvariant()}")
                .Concat(WaitingOnOwner > 0 ? [$"{WaitingOnOwner.ToString(CultureInfo.CurrentCulture)} {(WaitingOnOwner == 1 ? "waits" : "wait")} on you"] : []);

            return $"Objectives {string.Join(" · ", parts)}";
        }
    }

    /// <summary>"Under way: 4.20 Title, 4.21 Title and 2 more"; empty when none is under way.</summary>
    public string UnderWayText => UnderWay.Count == 0
        ? string.Empty
        : "Under way: " + string.Join(", ", UnderWay.Take(UnderWayNamed))
          + (UnderWay.Count > UnderWayNamed ? $" and {UnderWay.Count - UnderWayNamed} more" : string.Empty);

    /// <summary>Every state's count, Later included, for the bar's tooltip, so state is never colour alone.</summary>
    public string ToolTip => States.Count == 0
        ? "No objectives yet"
        : string.Join(", ", PlanState.All.Select(state => $"{Count(state)} {state.Word.ToLowerInvariant()}"))
          + (WaitingOnOwner > 0 ? $"; {WaitingOnOwner} waiting on you" : string.Empty);

    private static PlanState StateOf(ProjectObjective objective) =>
        objective.IsMarkedDone ? PlanState.Done : objective.State ?? PlanState.Next;

    private static bool Concerns(WaitItem wait, ProjectObjective objective) =>
        wait.Objective == objective.Number
        || wait.Objectives.Contains(objective.Number, StringComparer.Ordinal)
        || wait.Pieces.Any(piece => objective.Workstreams.Any(row => string.Equals(row.Slug, piece, StringComparison.OrdinalIgnoreCase)));
}
