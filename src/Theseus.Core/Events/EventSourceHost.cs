using Theseus.Core.Abstractions;
using Theseus.Core.Pack;

namespace Theseus.Core.Events;

/// <summary>Every event source of the loaded pack, started and stopped together.</summary>
public sealed class EventSourceHost : IAsyncDisposable
{
    private readonly IReadOnlyList<EventSourceRunner> _runners;
    private int _started;

    public EventSourceHost(
        IReadOnlyList<PackEventSource> sources,
        IPackProcessRunner processes,
        EventSourceOptions options,
        Func<string> watchLine,
        Func<EventLine, CancellationToken, Task> onLine,
        ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _runners = [.. sources.Select(source => new EventSourceRunner(source, processes, options, watchLine, onLine, clock))];

        foreach (EventSourceRunner runner in _runners)
        {
            runner.StatusChanged += _ => StatusChanged?.Invoke();
        }
    }

    /// <summary>Raised on a background thread whenever any source's status changes.</summary>
    public event Action? StatusChanged;

    public IReadOnlyList<EventSourceStatus> Statuses => [.. _runners.Select(runner => runner.Status)];

    /// <summary>Starts every source. Does nothing when they are already started.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            return;
        }

        foreach (EventSourceRunner runner in _runners)
        {
            runner.Start();
        }
    }

    public void WatchChanged()
    {
        foreach (EventSourceRunner runner in _runners)
        {
            runner.WatchChanged();
        }
    }

    public async ValueTask DisposeAsync() =>
        await Task.WhenAll(_runners.Select(runner => runner.DisposeAsync().AsTask())).ConfigureAwait(false);
}
