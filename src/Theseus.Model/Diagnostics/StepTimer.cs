namespace Theseus.Model.Diagnostics;

/// <summary>
/// Times the steps of a pass, such as a refresh or start-up, and knows which step is running, so the UI-lag heartbeat
/// can name what held the thread. A pass begun inside another counts as
/// one step of it. Meant for the UI thread; the gate only keeps a reader on another thread from seeing a torn list.
/// </summary>
public sealed class StepTimer
{
    private readonly TimeProvider _time;
    private readonly IStepLog _log;
    private readonly Lock _gate = new();
    private readonly List<Frame> _running = [];
    private readonly List<OpenPass> _passes = [];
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
            End(pass);
        }
    }

    /// <summary>Logs a pass timed elsewhere, such as one that waits off the thread between its steps.</summary>
    public void Report(string pass, TimeSpan took, IReadOnlyList<StepTime> steps) => _log.Pass(pass, took, steps);

    /// <summary>Begins a pass whose phases are marked as they finish, for one that spans more than one call, such as start-up.</summary>
    public void Begin(string pass)
    {
        lock (_gate)
        {
            long now = _time.GetTimestamp();
            _passes.Add(new OpenPass(pass, now, _running.Count) { LastEnd = now });
        }
    }

    /// <summary>
    /// Records the phase that has just finished in the named pass, or the innermost: the time since the pass began or
    /// since its last step or phase. A phase marked from the dispatcher may arrive while another pass is open inside a
    /// dialog's message loop, so it names its pass.
    /// </summary>
    public void Mark(string phase, string? passName = null)
    {
        StepTime done;
        string pass;

        lock (_gate)
        {
            OpenPass open = _passes[Find(passName)];
            long now = _time.GetTimestamp();

            done = new StepTime(phase, _time.GetElapsedTime(open.LastEnd, now));
            open.Steps.Add(done);
            open.LastEnd = now;
            pass = open.Name;
        }

        _log.Step(pass, done);
    }

    /// <summary>Ends the named pass, or the innermost, logs it, and gives its steps; a pass open inside it stays open.</summary>
    public IReadOnlyList<StepTime> End(string? passName = null)
    {
        OpenPass ended;
        TimeSpan took;

        lock (_gate)
        {
            int index = Find(passName);
            ended = _passes[index];
            _passes.RemoveAt(index);

            long now = _time.GetTimestamp();
            took = _time.GetElapsedTime(ended.Start, now);

            if (index > 0 && _passes[index - 1] is { } outer && outer.Depth == ended.Depth)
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

    private int Find(string? passName)
    {
        int index = passName is null ? _passes.Count - 1 : _passes.FindLastIndex(pass => pass.Name == passName);

        return index >= 0
            ? index
            : throw new InvalidOperationException(passName is null ? "No pass has begun." : $"No {passName} pass is open.");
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

            if (_passes.Count > 0 && _passes[^1] is { } open)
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
