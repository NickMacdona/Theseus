namespace Theseus.Model.Projects.UseCases;

/// <summary>
/// When the owner accepts a report, ticks the criteria its <c>Delivers:</c> line names, each with the report as its
/// evidence. Only what the report names is ticked: a criterion is never ticked by a check nobody ran, a criterion already
/// ticked keeps its own evidence, and a number project.md does not have is reported, not guessed at.
/// </summary>
public sealed class TickDeliveredCriteria
{
    private readonly Func<string, Func<string, string>, string> _write;
    private readonly PieceEvents? _events;

    /// <summary>Creates the use case.</summary>
    /// <param name="write">
    /// Applies an edit to a project's file, by name, and returns the text written, throwing
    /// <see cref="ProjectEditRefusedException"/> when it is refused: the board's own edit path.
    /// </param>
    /// <param name="events">Where criterion ticks are kept, with their time and who made them; null keeps none.</param>
    public TickDeliveredCriteria(Func<string, Func<string, string>, string> write, PieceEvents? events = null)
    {
        _write = write;
        _events = events;
    }

    /// <summary>Ticks what an accepted report delivered.</summary>
    /// <param name="project">The project's name.</param>
    /// <param name="report">Where the report is, as its evidence names it.</param>
    /// <param name="text">The report's text.</param>
    /// <param name="acceptedOn">The day the owner accepted it.</param>
    public DeliveredTicks Accepted(string project, string report, string text, DateOnly acceptedOn)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(text);

        IReadOnlyList<DeliveredCriterion> named = new DeliveredCriteria(text).Criteria;
        List<DeliveredCriterion> ticked = [];
        List<DeliveredCriterion> already = [];
        List<DeliveredCriterion> notFound = [];

        if (named.Count == 0)
        {
            return new DeliveredTicks(ticked, already, notFound);
        }

        string evidence = $"{report}, accepted {acceptedOn:yyyy-MM-dd}";
        _write(project, current =>
        {
            ticked.Clear();
            already.Clear();
            notFound.Clear();
            ProjectFile file = ProjectFileReader.Read(project, current).File
                               ?? throw new ProjectEditRefusedException("project.md does not read");
            string edited = current;

            foreach (DeliveredCriterion criterion in named)
            {
                ProjectCriterion? found = file.Objectives.FirstOrDefault(objective => objective.Number == criterion.Objective)?
                    .Criteria.ElementAtOrDefault(criterion.Place - 1);

                if (found is null)
                {
                    notFound.Add(criterion);

                    continue;
                }

                if (found.IsTicked)
                {
                    already.Add(criterion);

                    continue;
                }

                edited = ProjectFileEditor.SetCriterion(edited, criterion.Objective, criterion.Place - 1, found.Text, true);
                edited = ProjectFileEditor.SetCriterionNote(edited, criterion.Objective, criterion.Place - 1, found.Text,
                    ProjectCriterion.EvidenceLabel, evidence);
                ticked.Add(criterion);
            }

            return edited;
        });

        foreach (DeliveredCriterion criterion in ticked)
        {
            _events?.Criterion(project, criterion.Objective, criterion.Place - 1, true, null);
        }

        return new DeliveredTicks(ticked, already, notFound);
    }
}
