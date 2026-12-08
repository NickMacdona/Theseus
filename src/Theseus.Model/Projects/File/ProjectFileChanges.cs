namespace Theseus.Model.Projects;

/// <summary>
/// A project's changes as edits to its file's text: what the file store does with a change the project has made. A
/// change whose place the text no longer has is refused, as every <see cref="ProjectFileEditor"/> edit is.
/// </summary>
/// <param name="text">The file's text.</param>
public sealed class ProjectFileChanges(string text)
{
    /// <summary>Ticks a criterion with its evidence, or unticks it and takes its evidence away.</summary>
    public string Write(CriterionTick tick)
    {
        ArgumentNullException.ThrowIfNull(tick);

        string edited = ProjectFileEditor.SetCriterion(text, tick.Objective, tick.Index, tick.Text, tick.Ticked);

        return ProjectFileEditor.SetCriterionNote(edited, tick.Objective, tick.Index, tick.Text, ProjectCriterion.EvidenceLabel, tick.Evidence);
    }

    /// <summary>Adds an objective with its criteria and their waits; returns the text, its number and what moved down.</summary>
    public AddedObjective Write(ObjectiveAddition addition)
    {
        ArgumentNullException.ThrowIfNull(addition);

        AddedObjective added = ProjectFileEditor.AddObjective(text, addition.Phase, addition.Title, addition.Criteria, addition.Pipeline,
            addition.After, addition.State);

        return added with { Text = WithWaits(added.Text, added.Number, 0, addition.Criteria, addition.Waits) };
    }

    /// <summary>Adds criteria with their waits; returns the text and the place, from 0, of the first.</summary>
    public (string Text, int First) Write(CriteriaAddition addition)
    {
        ArgumentNullException.ThrowIfNull(addition);

        (string edited, int first) = ProjectFileEditor.SetCriteria(text, addition.Objective, addition.Criteria);

        return (WithWaits(edited, addition.Objective, first, addition.Criteria, addition.Waits), first);
    }

    /// <summary>Records a round; returns the text and the round's number.</summary>
    public (string Text, int Number) Write(RoundRecord round)
    {
        ArgumentNullException.ThrowIfNull(round);

        return ProjectFileEditor.AddRound(text, round.Name, round.Why, round.By, round.Began, round.Objectives);
    }

    /// <summary>Sets or removes what a criterion waits on.</summary>
    public string Write(WaitingChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return ProjectFileEditor.SetCriterionNote(text, change.Objective, change.Index, change.Text, CriterionWaiting.Label, change.Note);
    }

    private static string WithWaits(string edited, string objective, int first, IReadOnlyList<string> criteria, IReadOnlyList<CriterionWaiting?> waits)
    {
        for (int index = 0; index < waits.Count; index++)
        {
            if (waits[index] is { } wait)
            {
                edited = ProjectFileEditor.SetCriterionNote(edited, objective, first + index, criteria[index].Trim(), CriterionWaiting.Label,
                    wait.Line[CriterionWaiting.Label.Length..].Trim());
            }
        }

        return edited;
    }
}
