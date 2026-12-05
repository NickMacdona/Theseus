using System.Text;

namespace Theseus.Model.Projects;

/// <summary>
/// The plan at a glance, as Mermaid: one diagram of the phases in order with how many objectives each has met, and one of
/// the objectives of the phase the project is in, each with its state and criteria ticked.
/// </summary>
public sealed class PlanDiagram
{
    private readonly ProjectFile _file;

    /// <summary>Creates the diagrams of a project file's plan.</summary>
    public PlanDiagram(ProjectFile file) => _file = file ?? throw new ArgumentNullException(nameof(file));

    /// <summary>The phases, top to bottom.</summary>
    public string Phases()
    {
        StringBuilder text = new("flowchart TB\n");

        foreach (ProjectPhase phase in _file.Phases)
        {
            int met = phase.Objectives.Count(objective => objective.IsDone);
            text.Append($"  P{phase.Number}[\"Phase {phase.Number}: {Label(phase.Name)}<br/>{StateOf(phase)}, ")
                .Append($"{met} of {phase.Objectives.Count} objectives met\"]\n");
        }

        foreach ((ProjectPhase from, ProjectPhase to) in _file.Phases.Zip(_file.Phases.Skip(1)))
        {
            text.Append($"  P{from.Number} --> P{to.Number}\n");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>The phase the project is in, or null when every objective is done.</summary>
    public ProjectPhase? Current => _file.CurrentPhase;

    /// <summary>The objectives of the phase the project is in, one under another; empty when there is none.</summary>
    public string CurrentObjectives()
    {
        if (Current is not { Objectives.Count: > 0 } phase)
        {
            return string.Empty;
        }

        StringBuilder text = new("flowchart TB\n");
        text.Append($"  subgraph P{phase.Number}[\"Phase {phase.Number}: {Label(phase.Name)}\"]\n");

        foreach (ProjectObjective objective in phase.Objectives)
        {
            text.Append($"    {Id(objective)}[\"{objective.Number} {Label(objective.Title)}<br/>{StateOf(objective)}, ")
                .Append($"{objective.TickedCount} of {objective.Criteria.Count} criteria ticked\"]\n");
        }

        foreach ((ProjectObjective from, ProjectObjective to) in phase.Objectives.Zip(phase.Objectives.Skip(1)))
        {
            text.Append($"    {Id(from)} ~~~ {Id(to)}\n");
        }

        return text.Append("  end").ToString();
    }

    /// <summary>A phase's state as its heading writes it, else from its objectives.</summary>
    public string StateOf(ProjectPhase phase) =>
        phase?.State?.Word ?? (phase is { Objectives.Count: > 0 } && phase.Objectives.All(objective => objective.IsDone) ? "Done" : "no state written");

    /// <summary>An objective's state as its heading writes it, else from its criteria.</summary>
    public string StateOf(ProjectObjective objective) =>
        objective?.State?.Word ?? (objective is { IsDone: true } ? "Done" : "no state written");

    private static string Id(ProjectObjective objective) => $"O{objective.Number.Replace('.', '_')}";

    private static string Label(string text) => text
        .Replace("&", "#amp;", StringComparison.Ordinal)
        .Replace("\"", "#quot;", StringComparison.Ordinal)
        .Replace("<", "#lt;", StringComparison.Ordinal)
        .Replace(">", "#gt;", StringComparison.Ordinal)
        .Replace("`", string.Empty, StringComparison.Ordinal);
}
