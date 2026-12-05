namespace Theseus.Model.Projects.UseCases;

/// <summary>
/// The user accepted an objective's finished report: the criteria its <c>Delivers:</c> line names are ticked with the
/// report as their evidence, and the objective's heading is marked Done once every one of its criteria is ticked.
/// </summary>
public sealed class AcceptFinishedReport
{
    private readonly Func<string, Func<string, string>, string> _write;
    private readonly TickDeliveredCriteria _ticks;

    /// <summary>Creates the use case.</summary>
    /// <param name="write">
    /// Applies an edit to a project's file, by name, and returns the text written, throwing
    /// <see cref="ProjectEditRefusedException"/> when it is refused.
    /// </param>
    /// <param name="events">Where criterion ticks are kept; null keeps none.</param>
    public AcceptFinishedReport(Func<string, Func<string, string>, string> write, PieceEvents? events = null)
    {
        _write = write;
        _ticks = new TickDeliveredCriteria(write, events);
    }

    /// <summary>Ticks what the report delivered and marks its objective Done if nothing is left unticked; what it did.</summary>
    /// <param name="project">The project's name.</param>
    /// <param name="objective">The objective's number.</param>
    /// <param name="report">Where the report is.</param>
    /// <param name="text">The report's text.</param>
    /// <param name="acceptedOn">The day the user accepted it.</param>
    public FinishedReportOutcome Accepted(string project, string objective, string report, string text, DateOnly acceptedOn)
    {
        ArgumentNullException.ThrowIfNull(objective);

        DeliveredTicks ticks = _ticks.Accepted(project, report, text, acceptedOn);
        int open = 0;
        bool done = false;
        _write(project, current =>
        {
            ProjectObjective found = Find(project, current, objective);
            open = found.Criteria.Count - found.TickedCount;
            done = found.IsDone;

            return done ? MarkedDone(current, found) : current;
        });

        return new FinishedReportOutcome(ticks, open, done);
    }

    private static ProjectObjective Find(string project, string text, string number) =>
        ProjectFileReader.Read(project, text).File?.Objectives.FirstOrDefault(each => each.Number == number)
        ?? throw new ProjectEditRefusedException($"project.md has no objective {number}");

    private static string MarkedDone(string text, ProjectObjective objective)
    {
        if (objective.State == PlanState.Done)
        {
            return text;
        }

        string[] lines = text.Split('\n');
        string heading = lines[objective.Line - 1];
        bool carriageReturn = heading.EndsWith('\r');
        string bare = heading.TrimEnd('\r').TrimEnd();

        if (objective.State is { } state && bare.EndsWith(state.Suffix, StringComparison.Ordinal))
        {
            bare = bare[..^state.Suffix.Length];
        }

        lines[objective.Line - 1] = bare + PlanState.Done.Suffix + (carriageReturn ? "\r" : string.Empty);

        return string.Join('\n', lines);
    }
}
