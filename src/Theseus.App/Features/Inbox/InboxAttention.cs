using Theseus.App.ViewModels;
using Theseus.Core.Features;
using Theseus.Core.Inbox;

namespace Theseus.App.Features.Inbox;

/// <summary>
/// Where the owner is pointed at the Inbox from outside it: the toolbar count, the taskbar
/// overlay and the notification area icon all follow the panel's <see cref="InboxPanelViewModel.OpenCount"/>.
/// </summary>
internal sealed class InboxAttention
{
    private readonly ShellViewModel _shell;
    private readonly IOwnerDesktop _desktop;
    private readonly PanelRegistration _tab;
    private readonly InboxPanelViewModel _panel;
    private ITrayNotifier? _tray;

    public InboxAttention(ShellViewModel shell, IOwnerDesktop desktop, PanelRegistration tab, InboxPanelViewModel panel)
    {
        _shell = shell;
        _desktop = desktop;
        _tab = tab;
        _panel = panel;
        Toolbar = new WaitingOnYouViewModel(panel, OpenInbox);
        panel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(InboxPanelViewModel.OpenCount))
            {
                ShowCount();
            }
        };
        ShowCount();
    }

    public WaitingOnYouViewModel Toolbar { get; }

    /// <summary>The Inbox is on show in the active main window.</summary>
    public bool OwnerIsLooking =>
        _desktop.IsWindowActive && _shell.IsSessionsPanelOpen && ReferenceEquals(_shell.Regions.SidePanels.Selected, _tab);

    /// <summary>Puts the application's icon in the notification area. Its clicks open the Inbox in the window, brought to the front.</summary>
    public ITrayNotifier StartNotifier()
    {
        _tray = _desktop.StartNotifier(NotificationClicked);
        _tray.ShowWaitingCount(_panel.OpenCount);

        return _tray;
    }

    public void NotificationClicked()
    {
        _desktop.BringWindowToFront();
        OpenInbox();
    }

    public void OpenInbox()
    {
        _shell.IsSessionsPanelOpen = true;
        _shell.Regions.SidePanels.Selected = _tab;
    }

    private void ShowCount()
    {
        _desktop.ShowTaskbarOverlay(OwnerNoticeText.Overlay(_panel.OpenCount));
        _tray?.ShowWaitingCount(_panel.OpenCount);
    }
}
