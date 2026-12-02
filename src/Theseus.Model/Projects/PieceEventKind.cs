namespace Theseus.Model.Projects;

/// <summary>What happened to a piece of work, as <c>piece-events.jsonl</c> records it (7.3).</summary>
public enum PieceEventKind
{
    /// <summary>A session said, with now_at, that its card entered a stage.</summary>
    Stage,

    /// <summary>A session said, with now_at, that a stage was skipped, and why.</summary>
    StageSkipped,

    /// <summary>A criterion was ticked, by a session or by the owner.</summary>
    CriterionTicked,

    /// <summary>A criterion was unticked.</summary>
    CriterionUnticked,

    /// <summary>The owner accepted the piece's spec.</summary>
    SpecAccepted,

    /// <summary>
    /// The owner confirmed a report on the piece that does not finish it: a verdict other than done or go, or a report from
    /// a card that is neither the piece's own nor its verifier.
    /// </summary>
    ReportConfirmed,

    /// <summary>
    /// The piece finished, on an event its implementing session cannot cause: the owner confirmed its verifier's passing
    /// report, or its own report with a verdict of done or go (decision 10, 2026-11-27).
    /// </summary>
    Finished,

    /// <summary>The piece's own card was archived before it finished.</summary>
    Abandoned,

    /// <summary>A session recorded a decision in project.md; <see cref="PieceEvent.Text"/> is the decision, <see cref="PieceEvent.Detail"/> who made it.</summary>
    Decision,

    /// <summary>A session recorded a round; <see cref="PieceEvent.Text"/> is its name, <see cref="PieceEvent.Objective"/> the objectives in it.</summary>
    Round,

    /// <summary>A session said who a criterion waits on; <see cref="PieceEvent.Text"/> is the note written, or none when removed.</summary>
    Waiting,

    /// <summary>A session added an objective; <see cref="PieceEvent.Text"/> is its title.</summary>
    ObjectiveAdded,

    /// <summary>A session wrote criteria into an objective; <see cref="PieceEvent.Criterion"/> is the first written.</summary>
    CriteriaSet,

    /// <summary>
    /// A session reported back on a link. Kept because links.json holds only the latest report per link, and the morning
    /// standup (1.10) says when each was filed.
    /// </summary>
    Reported,

    /// <summary>A session's own line for the morning standup (1.10, standup_note); the latest in a window is shown.</summary>
    StandupNote,
}
