namespace Theseus.Core.Diagnostics;

/// <summary>
/// Times the steps of a pass, such as a refresh or start-up, and knows which step is running, so the UI-lag heartbeat
/// can name what held the thread (architecture remediation R0.4, 2026-12-01). A pass begun inside another counts as
/// one step of it. Meant for the UI thread; the gate only keeps a reader on another thread from seeing a torn list.
/// </summary>
public sealed class StepTimer
{
    private readonly TimeProvider _time;
    private readonly IStepLog _log;
    private readonly Lock _gate = new();
    private readonly List<Frame> _running = [];
    private readonly Stack<OpenPass> _passes = new();
    private StepTime? _longest;

    /// <summary>Creates a timer that reads the given clock and writes to the given log.</summary>
    public StepTimer(TimeProvider time, IStepLog log)
    {
        _time = time;
        _log = log;
    }

    /// <summary>The innermost step running now, or null.</summary>
    public string? Running
    {
        get
        {
            lock (_gate)
            {
                return _running.Count == 0 ? null : _running[^1].Name;
            }
        }
    }

    /// <summary>Runs one step and records how long it took, even when it throws.</summary>
    public void Time(string step, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        Frame frame;

        lock (_gate)
        {
            frame = new Frame(step, string.Join(" › ", _running.Select(each => each.Name).Append(step)), _time.GetTimestamp());
            _running.Add(frame);
        }

        try
        {
            action();
        }
        finally
        {
            Finish(frame);
        }
    }

    /// <summary>Runs a pass: begins it, runs the body, and ends it even when the body throws.</summary>
    public void Pass(string pass, Action body)
    {
        ArgumentNullException.ThrowIfNull(body);

        Begin(pass);

        try
        {
            body();
        }
        finally
        {
            End();
        }
    }

    /// <summary>Begins a pass whose phases are marked as they finish, for one that spans more than one call, such as start-up.</summary>
    public void Begin(string pass)
    {
        lock (_gate)
        {
            long now = _time.GetTimestamp();
            _passes.Push(new OpenPass(pass, now, _running.Count) { LastEnd = now });
        }
    }

    /// <summary>Records the phase that has just finished: the time since the pass began or since its last step or phase.</summary>
    public void Mark(string phase)
    {
        StepTime done;
        string pass;

        lock (_gate)
        {
            OpenPass open = _passes.Count == 0 ? throw new InvalidOperationException("No pass has begun.") : _passes.Peek();
            long now = _time.GetTimestamp();

            done = new StepTime(phase, _time.GetElapsedTime(open.LastEnd, now));
            open.Steps.Add(done);
            open.LastEnd = now;
            pass = open.Name;
        }

        _log.Step(pass, done);
    }

    /// <summary>Ends the innermost pass, logs it, and gives its steps.</summary>
    public IReadOnlyList<StepTime> End()
    {
        OpenPass ended;
        TimeSpan took;

        lock (_gate)
        {
            ended = _passes.Count == 0 ? throw new InvalidOperationException("No pass has begun.") : _passes.Pop();

            long now = _time.GetTimestamp();
            took = _time.GetElapsedTime(ended.Start, now);

            if (_passes.TryPeek(out OpenPass? outer) && outer.Depth == ended.Depth)
            {
                outer.Steps.Add(new StepTime(ended.Name, took));
                outer.LastEnd = now;
            }
        }

        _log.Pass(ended.Name, took, ended.Steps);

        return ended.Steps;
    }

    /// <summary>
    /// The step that took longest of its own time, its nested steps' time left out, since this was last asked; then
    /// forgets it. The heartbeat asks on every tick, so a stall is put down to the step that ran during it.
    /// </summary>
    public StepTime? TakeLongest()
    {
        lock (_gate)
        {
            StepTime? longest = _longest;
            _longest = null;

            return longest;
        }
    }

    private void Finish(Frame frame)
    {
        long now = _time.GetTimestamp();
        TimeSpan took = _time.GetElapsedTime(frame.Start, now);
        string? pass = null;

        lock (_gate)
        {
            _running.Remove(frame);

            if (_running.Count > 0)
            {
                _running[^1].Children += took;
            }

            TimeSpan own = took - frame.Children;

            if (_longest is null || own > _longest.Took)
            {
                _longest = new StepTime(frame.Path, own);
            }

            if (_passes.TryPeek(out OpenPass? open))
            {
                pass = open.Name;

                if (open.Depth == _running.Count)
                {
                    open.Steps.Add(new StepTime(frame.Path, took));
                    open.LastEnd = now;
                }
            }
        }

        _log.Step(pass, new StepTime(frame.Path, took));
    }

    private sealed class Frame(string name, string path, long start)
    {
        public string Name { get; } = name;

        public string Path { get; } = path;

        public long Start { get; } = start;

        public TimeSpan Children { get; set; }
    }

    private sealed class OpenPass(string name, long start, int depth)
    {
        public string Name { get; } = name;

        public long Start { get; } = start;

        public int Depth { get; } = depth;

        public long LastEnd { get; set; }

        public List<StepTime> Steps { get; } = [];
    }
}
