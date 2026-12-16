using Theseus.App.Features.Inbox;
using Theseus.Core.Inbox;

namespace Theseus.Tests.Inbox;

/// <summary>Records what would reach the taskbar and the notification area, and shows nothing.</summary>
internal sealed class RecordingDesktop : IOwnerDesktop
{
    public bool IsWindowActive { get; set; }

    public int BroughtToFront { get; private set; }

    public List<string?> Overlays { get; } = [];

    public RecordingNotifier? Notifier { get; private set; }

    public void BringWindowToFront() => BroughtToFront++;

    public void ShowTaskbarOverlay(string? text) => Overlays.Add(text);

    public ITrayNotifier StartNotifier(Action opened)
    {
        Notifier = new RecordingNotifier(opened);

        return Notifier;
    }
}

internal sealed class RecordingNotifier(Action opened) : ITrayNotifier
{
    public List<OwnerNotice> Shown { get; } = [];

    public List<int> Counts { get; } = [];

    public bool Disposed { get; private set; }

    public void Click() => opened();

    public void Show(OwnerNotice notice) => Shown.Add(notice);

    public void ShowWaitingCount(int count) => Counts.Add(count);

    public void Dispose() => Disposed = true;
}
