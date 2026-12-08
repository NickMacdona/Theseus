namespace Theseus.Model.Projects;

/// <summary>What the owner does for one "Waits for you" item, which picks its button (1.1f G36, G37a).</summary>
public enum WaitKind
{
    /// <summary>Accept a piece's spec (a bug's rule).</summary>
    AcceptSpec,

    /// <summary>Confirm a spec he accepted in a session's tab (1.1e item 28).</summary>
    ConfirmAcceptance,

    /// <summary>Answer a session in its terminal.</summary>
    Answer,

    /// <summary>An answer he gave on the board, waiting to be delivered to its session; nothing for him to do (2.4e).</summary>
    Delivering,

    /// <summary>Look at a card marked blocked.</summary>
    Unblock,

    /// <summary>Add a linked card to an objective in project.md.</summary>
    AddToObjective,

    /// <summary>Confirm a report back on the board.</summary>
    ConfirmReport,

    /// <summary>Approve or reject a proposal.</summary>
    Proposal,


    /// <summary>Allow or refuse a session's start of a card he paused (sessions-run-the-project item 13).</summary>
    StartRequest,

    /// <summary>Clear up verifier cards that should not be kept: copies of a build's check, or checks of another project's holdout.</summary>
    ClearVerifiers,


    /// <summary>
    /// A criterion's ask of the owner: he answers it, marks it done, or asks the lead, and the project file records it
    /// .
    /// </summary>
    Decide,

    /// <summary>A criterion's ask of someone other than the owner: said as theirs, never counted as his.</summary>
    Outside,

    /// <summary>A card's circuit breaker tripped; only the owner's Reset lets it run again.</summary>
    ResetBreaker,


    /// <summary>A card's headless run stopped at a budget limit; the owner can raise it, then start the card.</summary>
    RaiseBudget,

    /// <summary>
    /// A coding step whose review and tests did not converge in five passes: Theseus paused it, and the line names what it
    /// cannot get past. The owner resumes it to try again.
    /// </summary>
    ChecksStuck,

    /// <summary>
    /// A coding step whose pass of review and tests is under way but not running: a card of it could not be made or
    /// started, or has stopped without reporting. The owner starts it again or clears the pass.
    /// </summary>
    ChecksStalled,

    /// <summary>A card two projects' tables name: the owner keeps it in one, and its rows leave the others.</summary>
    KeepInOneProject,
}
