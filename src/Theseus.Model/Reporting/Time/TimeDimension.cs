namespace Theseus.Model.Reporting.Time;

/// <summary>What time can be grouped by (SUGGESTIONS.md section 2). Stage waits for a later increment.</summary>
public enum TimeDimension
{
    /// <summary>The project, or (no project).</summary>
    Project,

    /// <summary>The card.</summary>
    Card,

    /// <summary>The board row.</summary>
    Area,

    /// <summary>The local day.</summary>
    Day,

    /// <summary>The ISO week.</summary>
    Week,

    /// <summary>The Jira issue, or (no issue).</summary>
    Issue,

    /// <summary>Attended or machine.</summary>
    Kind,

    /// <summary>The work item, or (no work item).</summary>
    WorkItem,
}
