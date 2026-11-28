using System.Windows.Automation.Peers;

namespace Theseus.App.Controls;

/// <summary>One project tab's peer: a tab item, whose selection item pattern says whether it is the open project (Nigel, 2026-11-28).</summary>
public sealed class ProjectTabItemAutomationPeer(object item, ProjectTabListAutomationPeer list) : ListBoxItemAutomationPeer(item, list)
{
    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;
}
