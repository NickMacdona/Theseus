using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Theseus.App.Controls;

/// <summary>
/// The project tab strip's selector. It behaves as a list box, but tells UI Automation it is a tab list of tab items, so
/// Narrator announces the strip as tabs and the open project's tab as selected (project-tabs-look-like-tabs, 2026-11-28).
/// </summary>
public sealed class ProjectTabList : ListBox
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new ProjectTabListAutomationPeer(this);
}
