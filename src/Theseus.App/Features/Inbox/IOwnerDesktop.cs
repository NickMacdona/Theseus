using Theseus.Core.Inbox;

namespace Theseus.App.Features.Inbox;

/// <summary>
/// The parts of the Windows desktop outside the window's content that reach the owner: the
/// taskbar button and the notification area. A shared service, so tests hand in one that shows
/// nothing. Called on the UI thread.
/// </summary>
public interface IOwnerDesktop
{
    /// <summary>The main window is the active window and not minimised.</summary>
    bool IsWindowActive { get; }

    /// <summary>Restores the main window if it is minimised and brings it to the front.</summary>
    void BringWindowToFront();

    /// <summary>The text drawn over the window's taskbar button, or null for nothing.</summary>
    void ShowTaskbarOverlay(string? text);

    /// <summary>
    /// Puts the application's icon in the notification area, for notifications and the waiting count.
    /// <paramref name="opened"/> is called when the owner clicks a notification or the icon.
    /// </summary>
    ITrayNotifier StartNotifier(Action opened);
}

/// <summary>A notification area icon: the notifications it shows and the count in its tooltip. Disposing removes it.</summary>
public interface ITrayNotifier : IOwnerNotifier, IDisposable
{
    void ShowWaitingCount(int count);
}
