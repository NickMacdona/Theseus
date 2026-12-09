using Microsoft.Win32;
using Theseus.Core.Liveness;

namespace Theseus.App.Features.Liveness;

/// <summary>
/// Windows' suspend and resume broadcasts. Subscribed from a thread-pool thread, so the system
/// events class runs its own hidden message window on a thread of its own.
/// </summary>
internal sealed class SystemPowerNotifications : IPowerNotifications, IDisposable
{
    public SystemPowerNotifications() => SystemEvents.PowerModeChanged += OnPowerModeChanged;

    public event EventHandler<PowerTransition>? Changed;

    public void Dispose() => SystemEvents.PowerModeChanged -= OnPowerModeChanged;

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs change)
    {
        if (change.Mode == PowerModes.Suspend)
        {
            Changed?.Invoke(this, PowerTransition.Suspend);
        }
        else if (change.Mode == PowerModes.Resume)
        {
            Changed?.Invoke(this, PowerTransition.Resume);
        }
    }
}
