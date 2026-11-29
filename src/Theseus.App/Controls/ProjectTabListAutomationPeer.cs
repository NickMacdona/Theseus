using System.Windows.Automation.Peers;

namespace Theseus.App.Controls;

/// <summary>A <see cref="ProjectTabList"/>'s peer: a tab control whose items are tab items, keeping the list box's selection pattern (Nigel, 2026-11-28).</summary>
public sealed class ProjectTabListAutomationPeer(ProjectTabList owner) : ListBoxAutomationPeer(owner)
{
    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tab;

    /// <inheritdoc />
    protected override string GetClassNameCore() => nameof(ProjectTabList);

    /// <inheritdoc />
    protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => new ProjectTabItemAutomationPeer(item, this);
}
