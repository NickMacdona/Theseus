namespace Theseus.Model.Projects;

/// <summary>Why a project would not make a change asked of it.</summary>
public enum ProjectRefusalKind
{
    /// <summary>The project file does not read.</summary>
    DoesNotRead,

    /// <summary>The phase named is not in the project.</summary>
    NoSuchPhase,

    /// <summary>The objective named is not in the project.</summary>
    NoSuchObjective,

    /// <summary>The objective named is in another phase than the one given.</summary>
    NotInPhase,

    /// <summary>The criterion at that place no longer reads as the caller saw it.</summary>
    ChangedSince,

    /// <summary>A tick names no evidence.</summary>
    NeedsEvidence,

    /// <summary>No criterion was given.</summary>
    NoCriteria,

    /// <summary>The objective would have a criterion twice.</summary>
    CriterionTwice,

    /// <summary>There are more waiting entries than criteria.</summary>
    MoreWaitsThanCriteria,

    /// <summary>A waiting entry is not a wait on work.</summary>
    NotAWait,

    /// <summary>A waiting entry waits on a person, which only a wait with a question and its answers may.</summary>
    WaitsOnAPerson,

    /// <summary>A round names no objective.</summary>
    NoObjectivesNamed,

    /// <summary>A ticked criterion waits on no one.</summary>
    Ticked,

    /// <summary>Whom a criterion waits on cannot be written, or a wait on work does not say what it waits for.</summary>
    NotAWho,

    /// <summary>A wait on a person has no question ending in a question mark, or not 2 to 4 answers that can be written.</summary>
    NotAQuestion,

    /// <summary>The owner has already answered the question.</summary>
    AlreadyAnswered,
}
