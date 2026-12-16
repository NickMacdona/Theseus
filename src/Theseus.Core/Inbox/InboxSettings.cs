namespace Theseus.Core.Inbox;

/// <summary>The inbox feature's machine-level settings, in <c>features/inbox.json</c>.</summary>
public sealed class InboxSettings
{
    public const string FeatureName = "inbox";

    /// <summary>
    /// Whether something newly waiting on the owner raises a desktop notification. The taskbar
    /// count and the toolbar count show either way.
    /// </summary>
    public bool Notifications { get; init; } = true;
}
