namespace Theseus.Model.Projects;

/// <summary>Which reason a card is stopped for (1.1e AC 12).</summary>
public enum WhyStoppedKind
{
    /// <summary>Its report back was confirmed, or it is in its last stage: its ▶ is Restart for more work.</summary>
    Done,

    /// <summary>In its stopped project's run state: its ▶ starts the project.</summary>
    ProjectStopped,

    /// <summary>Paused by a project's session, through pause_workstream (1.1e AC 14): a project Start skips it.</summary>
    PausedBy,

    /// <summary>Stopped by hand while its project ran: the project does not start it again.</summary>
    StoppedByYou,
}
