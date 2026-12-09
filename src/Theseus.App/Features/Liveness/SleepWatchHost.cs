using Theseus.Core.Diagnostics;
using Theseus.Core.Liveness;

namespace Theseus.App.Features.Liveness;

/// <summary>
/// Runs the sleep watch for the life of the application: the power notifications and a timer that
/// ticks the clock-gap detector. Started by the first refresh rather than at registration, so
/// composing the board starts nothing.
/// </summary>
internal sealed class SleepWatchHost(SleepWatch watch, Func<IPowerNotifications> power, TimeSpan tick) : IDisposable
{
    private readonly Lock _gate = new();
    private IPowerNotifications? _power;
    private Timer? _timer;
    private bool _disposed;

    public bool IsStarted
    {
        get
        {
            lock (_gate)
            {
                return _timer is not null;
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_timer is not null || _disposed)
            {
                return;
            }

            _power = power();
            watch.Attach(_power);
            watch.Tick();
            _timer = new Timer(_ => watch.Tick(), null, tick, tick);
        }

        TheseusLog.Information("Watching for sleep through power notifications and a clock tick every {Seconds}s", tick.TotalSeconds);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer?.Dispose();
            (_power as IDisposable)?.Dispose();
        }
    }
}
