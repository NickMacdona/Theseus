using Theseus.Core.Abstractions;

namespace Theseus.Core.Liveness;

/// <summary>
/// Finds out when the machine slept, two ways, either of which is enough: the operating system's
/// suspend and resume notifications, and a gap in the wall clock between two ticks that is much
/// longer than the tick interval. Detection is in memory and cannot fail; what it found is written
/// to the sleep log by <see cref="FlushAsync"/>, where a sleep reported by both is kept once.
/// </summary>
public sealed class SleepWatch
{
    private readonly ISleepLog _log;
    private readonly ISystemClock _clock;
    private readonly TimeSpan _longestTick;
    private readonly TimeZoneInfo _zone;
    private readonly Lock _gate = new();
    private readonly List<SleepInterval> _found = [];
    private DateTimeOffset? _lastTick;
    private DateTimeOffset? _suspendedAt;

    public SleepWatch(ISleepLog log, ISystemClock clock, LivenessSettings settings, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(zone);

        _log = log;
        _clock = clock;
        _longestTick = settings.GapTickInterval + settings.GapTolerance;
        _zone = zone;
    }

    public void Attach(IPowerNotifications power)
    {
        ArgumentNullException.ThrowIfNull(power);

        power.Changed += (_, transition) => Power(transition);
    }

    public void Power(PowerTransition transition)
    {
        DateTimeOffset now = _clock.UtcNow;

        lock (_gate)
        {
            if (transition == PowerTransition.Suspend)
            {
                _suspendedAt = now;
            }
            else if (_suspendedAt is { } start)
            {
                _suspendedAt = null;

                if (now > start)
                {
                    _found.Add(new SleepInterval(start, now, SleepInterval.PowerSource));
                }
            }
        }
    }

    /// <summary>One look at the clock. Called by a timer and before every liveness evaluation.</summary>
    public void Tick()
    {
        DateTimeOffset now = _clock.UtcNow;

        lock (_gate)
        {
            if (_lastTick is { } last && now - last > _longestTick)
            {
                _found.Add(new SleepInterval(last, now, SleepInterval.ClockGapSource));
            }
            else if (_suspendedAt is { } suspended && now - suspended > _longestTick)
            {
                // The clock kept running well past a suspend notice, so that suspend never happened.
                _suspendedAt = null;
            }

            if (_lastTick is null || now > _lastTick)
            {
                _lastTick = now;
            }
        }
    }

    /// <summary>Records what was found since the last flush and returns a notice for each sleep newly recorded.</summary>
    public async Task<IReadOnlyList<string>> FlushAsync(CancellationToken cancellationToken)
    {
        List<SleepInterval> found;

        lock (_gate)
        {
            found = [.. _found];
            _found.Clear();
        }

        List<string> notices = [];

        for (int index = 0; index < found.Count; index++)
        {
            try
            {
                if (await _log.RecordAsync(found[index], cancellationToken).ConfigureAwait(false))
                {
                    notices.Add(LivenessText.SleepNotice(found[index], _zone));
                }
            }
            catch
            {
                lock (_gate)
                {
                    _found.InsertRange(0, found.Skip(index));
                }

                throw;
            }
        }

        return notices;
    }
}
