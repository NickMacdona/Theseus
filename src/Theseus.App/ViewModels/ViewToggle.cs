namespace Theseus.App.ViewModels;

/// <summary>Which view is open, as the project commands need it: the board, All projects or a project.</summary>
public static class ViewToggle
{
    /// <summary>
    /// Why a project command (Start, Stop, Close, Archive, New workstream in it) cannot act, or null when a project's tab is
    /// open.
    /// </summary>
    public static string? WhyNoProject(bool inView, bool allProjects) =>
        !inView ? "Open a project to act on it"
        : allProjects ? "Open a project's tab to act on it"
        : null;
}
