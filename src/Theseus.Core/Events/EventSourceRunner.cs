using System.Diagnostics;
using Theseus.Core.Abstractions;
using Theseus.Core.Diagnostics;
using Theseus.Core.Pack;

namespace Theseus.Core.Events;

public enum EventSourceState
{
    NotStarted,
    Running,

    /// <summary>Running, but the source says it cannot do all of its work, or a line it sent could not be processed.</summary>
    Degraded,

    /// <summary>Exited; waiting to be started again.</summary>
    Restarting,

    /// <summary>Exited at once several times in a row. Still retried, at the longest wait.</summary>
    Failed,
    Stopped,
}

/// <param name="SkippedLines">Lines that were not valid JSON, or of a type or version this build does not read.</param>
/// <param name="Restarts">How many times the source has exited since the application started.</param>
public sealed record EventSourceStatus(string Source, EventSourceState State, string Message, int SkippedLines, int Restarts);

public sealed record EventSourceOptions
{
    public static EventSourceOptions Default { get; } = new();

    /// <summary>The wait before the first restart. Doubles with each exit that follows a short run.</summary>
    public TimeSpan InitialBackoff { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan MaximumBackoff { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>A source that ran at least this long is taken to have been working, and the wait starts over.</summary>
    public TimeSpan StableAfter { get; init; } = TimeSpan.FromSeconds(30);

    public int FailedAfterQuickExits { get; init; } = 3;

    /// <summary>How long a source is given to exit once its stdin is closed, before it is killed.</summary>
    public TimeSpan StopGrace { get; init; } = TimeSpan.FromSeconds(3);

    public IReadOnlyDictionary<string, string>? Environment { get; init; }
}

/// <summary>
/// Keeps one event source running: starts it, tells it the watch list at start and whenever the
/// list changes, reads its lines on a background loop, and starts it again when it exits. A line
/// that cannot be read is logged, counted and skipped.
/// </summary>
public sealed class EventSourceRunner : IAsyncDisposable
{
    private readonly PackEventSource _source;
    private readonly IPackProcessRunner _processes;
    private readonly EventSourceOptions _options;
    private readonly Func<string> _watchLine;
    private readonly Func<EventLine, CancellationToken, Task> _onLine;
    private readonly ISystemClock _clock;
    private readonly CancellationTokenSource _stopping = new();
    private readonly SemaphoreSlim _watchTurn = new(1, 1);
    private readonly Lock _gate = new();
    private EventSourceStatus _status;
    private IPackProcess? _process;
    private string? _watchSent;
    private bool _lineFailed;
    private bool _unproven;
    private Task? _loop;

    /// <param name="watchLine">The current watch line. Called whenever one is about to be sent.</param>
    /// <param name="onLine">Takes each state and thread line. A throw marks the source degraded; the loop carries on.</param>
    public EventSourceRunner(
        PackEventSource source,
        IPackProcessRunner processes,
        EventSourceOptions options,
        Func<string> watchLine,
        Func<EventLine, CancellationToken, Task> onLine,
        ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(watchLine);
        ArgumentNullException.ThrowIfNull(onLine);
        ArgumentNullException.ThrowIfNull(clock);

        _source = source;
        _processes = processes;
        _options = options;
        _watchLine = watchLine;
        _onLine = onLine;
        _clock = clock;
        _status = new EventSourceStatus(source.Name, EventSourceState.NotStarted, "Not started.", 0, 0);
    }

    /// <summary>Raised on a background thread whenever <see cref="Status"/> changes.</summary>
    public event Action<EventSourceStatus>? StatusChanged;

    public EventSourceStatus Status
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    /// <exception cref="InvalidOperationException">Already started.</exception>
    public void Start()
    {
        lock (_gate)
        {
            if (_loop is not null)
            {
                throw new InvalidOperationException($"The event source '{_source.Name}' has already been started.");
            }

            _loop = Task.Run(() => RunAsync(_stopping.Token));
        }
    }

    /// <summary>Sends the watch line if it differs from the one the running source was last sent. Returns at once.</summary>
    public void WatchChanged() => _ = Task.Run(() => SendWatchAsync(_stopping.Token));

    /// <summary>Stops the source: its stdin is closed, it is given <see cref="EventSourceOptions.StopGrace"/> to exit, then killed.</summary>
    public async ValueTask DisposeAsync()
    {
        Task? loop;

        lock (_gate)
        {
            loop = _loop;
        }

        if (_stopping.IsCancellationRequested)
        {
            return;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);

        if (loop is not null)
        {
            await loop.ConfigureAwait(false);
        }

        Set(EventSourceState.Stopped, "Stopped.");
    }

    private async Task RunAsync(CancellationToken stopping)
    {
        TimeSpan backoff = _options.InitialBackoff;
        int quickExits = 0;

        while (!stopping.IsCancellationRequested)
        {
            Stopwatch ran = Stopwatch.StartNew();
            string ended;

            try
            {
                ended = await RunOnceAsync(stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (PackProcessStartException exception)
            {
                ended = exception.Message;
            }

            if (ran.Elapsed >= _options.StableAfter)
            {
                backoff = _options.InitialBackoff;
                quickExits = 0;
            }
            else
            {
                quickExits++;
            }

            bool failed = quickExits >= _options.FailedAfterQuickExits;

            lock (_gate)
            {
                _unproven = failed;
            }
            TimeSpan wait = failed ? _options.MaximumBackoff : backoff;

            backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, _options.MaximumBackoff.Ticks));

            TheseusLog.Warning("Event source {Source} stopped: {Ended} Starting it again in {Wait}", _source.Name, ended, wait);
            Set(
                failed ? EventSourceState.Failed : EventSourceState.Restarting,
                failed
                    ? $"{ended} It has exited {quickExits} times in a row without staying up; trying again every {Words(wait)}."
                    : $"{ended} Starting it again in {Words(wait)}.",
                restarted: true);

            try
            {
                await Task.Delay(wait, stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task<string> RunOnceAsync(CancellationToken stopping)
    {
        IPackProcess process = await _processes
            .StartAsync(_source, _options.Environment, line => TheseusLog.Information("Event source {Source}: {Line}", _source.Name, line), stopping)
            .ConfigureAwait(false);

        try
        {
            bool unproven;

            lock (_gate)
            {
                _process = process;
                _watchSent = null;
                _lineFailed = false;
                unproven = _unproven;
            }

            TheseusLog.Information("Event source {Source} started as process {ProcessId}", _source.Name, process.ProcessId);

            // A source that has just failed several starts in a row stays reported as failed until
            // it sends a line, or the owner would be told it is running every time it is retried.
            if (!unproven)
            {
                Set(EventSourceState.Running, "Running.");
            }

            await SendWatchAsync(stopping).ConfigureAwait(false);

            await foreach (string line in process.ReadLinesAsync(stopping).ConfigureAwait(false))
            {
                await HandleAsync(line, stopping).ConfigureAwait(false);
            }

            int exitCode = await process.Exited.WaitAsync(stopping).ConfigureAwait(false);

            return $"It exited with code {exitCode}.";
        }
        finally
        {
            lock (_gate)
            {
                _process = null;
            }

            if (stopping.IsCancellationRequested)
            {
                PackStopResult stopped = await process.StopAsync(_options.StopGrace, CancellationToken.None).ConfigureAwait(false);

                TheseusLog.Information("Event source {Source} stopped: {Result}", _source.Name, stopped);
            }

            await process.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleAsync(string text, CancellationToken stopping)
    {
        EventLine line = EventLineParser.Parse(text, _clock.UtcNow);

        switch (line)
        {
            case EventLine.Skipped skipped:
                TheseusLog.Warning("Event source {Source} sent a line that was skipped ({Reason}): {Line}",
                    _source.Name, skipped.Reason, text.Length <= 500 ? text : text[..500]);
                Skipped();

                return;

            case EventLine.Status status:
                lock (_gate)
                {
                    _lineFailed = false;
                    _unproven = false;
                }

                Set(
                    status.Health == EventSourceHealth.Ok ? EventSourceState.Running : EventSourceState.Degraded,
                    status.Message.Length > 0 ? status.Message : status.Health == EventSourceHealth.Ok ? "Running." : "The source reports it is degraded.");

                return;
        }

        try
        {
            await _onLine(line, stopping).ConfigureAwait(false);

            bool recovered;

            lock (_gate)
            {
                recovered = _lineFailed || _unproven;
                _lineFailed = false;
                _unproven = false;
            }

            if (recovered)
            {
                Set(EventSourceState.Running, "Running.");
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The ledger was left as it was, so the source's next poll derives the same facts again;
            // until one goes through, the owner sees why nothing is arriving.
            TheseusLog.Error(exception, "A line from event source {Source} could not be processed", _source.Name);

            lock (_gate)
            {
                _lineFailed = true;
            }

            Set(EventSourceState.Degraded, $"A line it sent could not be processed: {exception.Message}");
        }
    }

    private async Task SendWatchAsync(CancellationToken stopping)
    {
        try
        {
            await _watchTurn.WaitAsync(stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            IPackProcess? process;
            string? sent;

            lock (_gate)
            {
                process = _process;
                sent = _watchSent;
            }

            string line = _watchLine();

            if (process is null || line == sent)
            {
                return;
            }

            await process.WriteLineAsync(line, stopping).ConfigureAwait(false);

            lock (_gate)
            {
                if (ReferenceEquals(_process, process))
                {
                    _watchSent = line;
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // The source has gone, or is going: the loop notices the exit and the next start sends the list.
            TheseusLog.Warning(exception, "The watch list could not be written to event source {Source}", _source.Name);
        }
        finally
        {
            _watchTurn.Release();
        }
    }

    private void Skipped()
    {
        EventSourceStatus changed;

        lock (_gate)
        {
            _status = _status with { SkippedLines = _status.SkippedLines + 1 };
            changed = _status;
        }

        StatusChanged?.Invoke(changed);
    }

    private void Set(EventSourceState state, string message, bool restarted = false)
    {
        EventSourceStatus changed;

        lock (_gate)
        {
            EventSourceStatus next = _status with
            {
                State = state,
                Message = message,
                Restarts = _status.Restarts + (restarted ? 1 : 0),
            };

            if (next == _status)
            {
                return;
            }

            _status = next;
            changed = next;
        }

        StatusChanged?.Invoke(changed);
    }

    private static string Words(TimeSpan wait) =>
        wait.TotalSeconds < 1 ? $"{wait.TotalMilliseconds:0} ms"
        : wait.TotalMinutes < 1 ? $"{wait.TotalSeconds:0} s"
        : $"{wait.TotalMinutes:0.#} min";
}
