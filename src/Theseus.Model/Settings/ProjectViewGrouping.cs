namespace Theseus.Model.Settings;

/// <summary>
/// How a project's view groups its pieces of work, kept per project like the board's View › Rows by (1.1d AC 45;
/// decision 5).
/// </summary>
public enum ProjectViewGrouping
{
    /// <summary>The tree of hand-overs, time running down the page.</summary>
    Flow,

    /// <summary>Under the project file's phases and objectives, as headings that fold.</summary>
    Objectives,
}
