namespace Theseus.Model.Reporting.Time;

/// <summary>
/// The words the Time window and its exports use for what is missing, in plain words (memory plain-words-not-theseus-jargon,
/// 2026-11-27): the named untracked rows are never hidden, and attended time with no data reads "not measured", never 0.
/// </summary>
public static class TimeLabels
{
    /// <summary>Time no session had put under a Jira issue.</summary>
    public const string NoIssue = "(no issue)";

    /// <summary>Ad hoc work, in no project.</summary>
    public const string NoProject = "(no project)";

    /// <summary>Time in no work item.</summary>
    public const string NoWorkItem = "(no work item)";

    /// <summary>A card on no row of the board.</summary>
    public const string NoArea = "(no area)";

    /// <summary>Time with no stage reported.</summary>
    public const string NoStage = "(no stage)";

    /// <summary>Attended time over a stretch the sampler could not see.</summary>
    public const string NotMeasured = "not measured";

    /// <summary>The total row.</summary>
    public const string Total = "Total";
}
