namespace Theseus.Model.Projects;

/// <summary>Who accepts a report filed on a link.</summary>
public enum ReportGateKind
{
    /// <summary>The user, in the report window: an objective's finished report, or any report outside a project's steps.</summary>
    Owner,

    /// <summary>Theseus, as it arrives: a report between steps whose checks have converged, or that has no checks.</summary>
    Theseus,

    /// <summary>Theseus, once the step's review and tests converge; nobody is asked meanwhile.</summary>
    AfterChecks,
}
