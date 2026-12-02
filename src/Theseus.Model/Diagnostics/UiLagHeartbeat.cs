namespace Theseus.Model.Diagnostics;

/// <summary>
/// Ticked by a timer on the UI thread: a tick later than its interval by more than the threshold means the thread was
/// busy, and is logged with the step that held it (Nigel, 2026-12-01). The board froze for
/// seconds at a time with nothing in the log to say why.
/// </summary>
public sealed class UiLagHeartbeat
{
    private readonly TimeProvider _time;
    private readonly StepTimer _steps;
    private readonly IStepLog _log;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _threshold;
    private long? _last;

    /// <summary>Creates a heartbeat for a timer of the given interval, logging any lag over the threshold.</summary>
    public UiLagHeartbeat(TimeProvider time, StepTimer steps, IStepLog log, TimeSpan interval, TimeSpan threshold)
    {
        _time = time;
        _steps = steps;
        _log = log;
        _interval = interval;
        _threshold = threshold;
    }

    /// <summary>The longest lag seen since the heartbeat began.</summary>
    public TimeSpan Longest { get; private set; }

    /// <summary>
    /// Forgets the last tick, so the next only starts the clock again: called when the machine resumes from sleep, which
    /// would otherwise read as a stall as long as the sleep.
    /// </summary>
    public void Resume() => _last = null;

    /// <summary>Called by the timer on each tick.</summary>
    public void Tick()
    {
        long now = _time.GetTimestamp();
        StepTime? step = _steps.TakeLongest();

        if (_last is not { } last)
        {
            _last = now;

            return;
        }

        _last = now;

        TimeSpan lag = _time.GetElapsedTime(last, now) - _interval;

        if (lag > Longest)
        {
            Longest = lag;
        }

        if (lag > _threshold)
        {
            _log.Stall(lag, step);
        }
    }
}
