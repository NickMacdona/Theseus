using Theseus.Model.Domain;

namespace Theseus.Model.Running;

/// <summary>
/// The mode a card runs in: its own, else its project's default, else headless for a verifier or scenario writer, whose
/// work nobody watches, else a tab.
/// </summary>
public static class RunModeChoice
{
    /// <summary>The card's mode.</summary>
    public static RunMode For(Workstream workstream, IReadOnlyDictionary<string, RunMode> projectModes)
    {
        ArgumentNullException.ThrowIfNull(workstream);
        ArgumentNullException.ThrowIfNull(projectModes);

        if (workstream.RunMode is { } own)
        {
            return own;
        }

        if (workstream.Project is { } project && projectModes.TryGetValue(project, out RunMode projectMode))
        {
            return projectMode;
        }

        return workstream.Role is WorkstreamRole.Verifier or WorkstreamRole.ScenarioWriter or WorkstreamRole.Reviewer or WorkstreamRole.Tester ? RunMode.Headless : RunMode.Tab;
    }
}
