namespace Theseus.Model.Projects;

/// <summary>Where the gate after a stage stands, the owner's spec gate included.</summary>
public enum GateState
{
    /// <summary>The stage has not been reached: for the owner's gate, no spec is written yet.</summary>
    NotReached,

    /// <summary>Reached and not passed yet: for the spec, waiting on the owner.</summary>
    Waiting,

    /// <summary>Passed: for the owner's gate, accepted at the version on disk now.</summary>
    Passed,

    /// <summary>The owner accepted the spec, and it has changed since; waiting on him again.</summary>
    ChangedSinceAccepted,

    /// <summary>At or past verify with no evidence file or no result block: never shown as passed.</summary>
    NoEvidence,

    /// <summary>Not reached, though a later stage was: a bug whose fix needed no rule, or an artefact never written.</summary>
    Skipped,

    /// <summary>The session reported the owner accepted it in its tab; it waits for him to confirm on the board.</summary>
    ReportedWaitingForConfirmation,
}
