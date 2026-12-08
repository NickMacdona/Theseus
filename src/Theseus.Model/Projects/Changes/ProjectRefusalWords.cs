namespace Theseus.Model.Projects;

/// <summary>A refusal in words, the same for a session's tool and the owner's button.</summary>
/// <param name="refusal">The refusal.</param>
public sealed class ProjectRefusalWords(ProjectRefusal refusal)
{
    /// <summary>Why the change was not made, as a clause each caller frames in its own way.</summary>
    public string Text => refusal.Kind switch
    {
        ProjectRefusalKind.DoesNotRead => $"the file does not read: {refusal.Text}",
        ProjectRefusalKind.NoSuchPhase => $"there is no phase {refusal.Phase}",
        ProjectRefusalKind.NoSuchObjective => $"there is no objective {refusal.Objective}",
        ProjectRefusalKind.NotInPhase => $"objective {refusal.Objective} is not in phase {refusal.Phase}",
        ProjectRefusalKind.ChangedSince =>
            $"criterion {refusal.Criterion} of objective {refusal.Objective} no longer reads \"{refusal.Text}\" in the file; it is shown again as the file has it",
        ProjectRefusalKind.NeedsEvidence => "a tick needs its evidence: a one-line pointer to what shows the criterion is met",
        ProjectRefusalKind.NoCriteria => "at least one criterion is needed",
        ProjectRefusalKind.CriterionTwice => $"objective {refusal.Objective} would have the criterion \"{refusal.Text}\" twice",
        ProjectRefusalKind.MoreWaitsThanCriteria => "waiting has one entry per criterion, in the same order; it has more than there are criteria",
        ProjectRefusalKind.NotAWait => $"waiting entry '{refusal.Text}' is not 'work: <what>'",
        ProjectRefusalKind.WaitsOnAPerson =>
            $"waiting entry '{refusal.Text}' waits on a person: write the criterion without it, then call set_waiting with the question and its options",
        ProjectRefusalKind.NoObjectivesNamed => "a round names the objectives it adds or reopens",
        ProjectRefusalKind.Ticked => $"criterion {refusal.Criterion} of objective {refusal.Objective} is ticked, so it waits on no one",
        ProjectRefusalKind.NotAWho =>
            $"who is owner, work, none, or the name of whoever else it waits on ({WaitingAsk.LongestWho} characters at most, no colon or semicolon); work needs what it waits for",
        ProjectRefusalKind.NotAQuestion => "a wait on a person needs question, one sentence a colleague understands with no context, "
                                           + "ending in \"?\", and options, 2 to 4 short answers each naming an action and its outcome, with no | [ ] or ; (and none of | [ ] in the question). "
                                           + "For example: question \"Which night can the bug-fixing project run unattended?\", "
                                           + "options [\"Tonight\", \"Tomorrow night\"]. If the answers cannot be listed, split the question until they can; "
                                           + "answering in his own words is a last resort",
        ProjectRefusalKind.AlreadyAnswered =>
            $"the owner already answered \"{refusal.Text}\": {refusal.Answer}. Act on that answer rather than asking again",
        _ => throw new InvalidOperationException($"{refusal.Kind} has no words"),
    };

    /// <inheritdoc/>
    public override string ToString() => Text;
}
