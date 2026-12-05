namespace Theseus.Model.Projects;

/// <summary>A phase of the project file and its objectives, for the view grouped by objectives (1.1d AC 46).</summary>
/// <param name="Phase">The phase.</param>
/// <param name="Objectives">Every objective of the phase, in file order, each with its pieces of work.</param>
public sealed record PhaseGroup(ProjectPhase Phase, IReadOnlyList<ObjectiveGroup> Objectives)
{
    /// <summary>How many of its objectives project.md marks Done.</summary>
    public int ObjectivesDone => Objectives.Count(group => group.Objective?.IsMarkedDone == true);

    /// <summary>Whether project.md marks it Done; a done phase starts folded.</summary>
    public bool IsDone => Phase.IsMarkedDone;
}
