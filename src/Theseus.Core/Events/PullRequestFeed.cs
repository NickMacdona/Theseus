using System.Collections.Immutable;
using Theseus.Core.Abstractions;

namespace Theseus.Core.Events;

/// <summary>
/// Takes each line an event source sent, keeps the ledger and its file, and hands facts and threads
/// to subscribers. The file is written only when a state changed something.
/// </summary>
public sealed class PullRequestFeed : IPullRequestFeed, IDisposable
{
    public static readonly TimeSpan ClosedRetention = TimeSpan.FromDays(30);

    private readonly PullRequestLedgerFile _file;
    private readonly ISystemClock _clock;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private ImmutableList<Func<PullRequestFact, CancellationToken, Task>> _factHandlers = [];
    private ImmutableList<Func<PullRequestThread, CancellationToken, Task>> _threadHandlers = [];
    private PullRequestLedger? _ledger;

    public PullRequestFeed(PullRequestLedgerFile file, ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(clock);

        _file = file;
        _clock = clock;
    }

    /// <summary>Raised on a background thread after a state changed what the ledger holds.</summary>
    public event Action? Changed;

    /// <inheritdoc />
    public IDisposable Subscribe(Func<PullRequestFact, CancellationToken, Task> onFact)
    {
        ArgumentNullException.ThrowIfNull(onFact);

        ImmutableInterlocked.Update(ref _factHandlers, handlers => handlers.Add(onFact));

        return new Subscription(() => ImmutableInterlocked.Update(ref _factHandlers, handlers => handlers.Remove(onFact)));
    }

    /// <inheritdoc />
    public IDisposable SubscribeThreads(Func<PullRequestThread, CancellationToken, Task> onThread)
    {
        ArgumentNullException.ThrowIfNull(onThread);

        ImmutableInterlocked.Update(ref _threadHandlers, handlers => handlers.Add(onThread));

        return new Subscription(() => ImmutableInterlocked.Update(ref _threadHandlers, handlers => handlers.Remove(onThread)));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PullRequestRecord>> RecordsAsync(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return (await LedgerAsync(cancellationToken).ConfigureAwait(false)).Records;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <inheritdoc />
    public async Task<PullRequestRecord?> FindAsync(string url, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return (await LedgerAsync(cancellationToken).ConfigureAwait(false)).FindByUrl(url);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Takes one line. A status or skipped line is not for the feed and is ignored. When a handler
    /// throws, the ledger is left as it was, so the source's next poll derives the same facts again,
    /// and the failure is rethrown once every handler has had its turn.
    /// </summary>
    public async Task AcceptAsync(EventLine line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line is EventLine.Thread thread)
        {
            await HandAsync(_threadHandlers, thread.Value, cancellationToken).ConfigureAwait(false);

            return;
        }

        if (line is not EventLine.State state)
        {
            return;
        }

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            PullRequestLedger ledger = await LedgerAsync(cancellationToken).ConfigureAwait(false);
            LedgerChange change = ledger.Apply(state.Value);

            if (!change.Changed)
            {
                return;
            }

            try
            {
                foreach (PullRequestFact fact in change.Facts)
                {
                    await HandAsync(_factHandlers, fact, cancellationToken).ConfigureAwait(false);
                }

                await _file.WriteAsync(ledger, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                ledger.Restore(change);

                throw;
            }
        }
        finally
        {
            _turn.Release();
        }

        Changed?.Invoke();
    }

    public void Dispose() => _turn.Dispose();

    private static async Task HandAsync<T>(
        ImmutableList<Func<T, CancellationToken, Task>> handlers, T item, CancellationToken cancellationToken)
    {
        List<Exception> failures = [];

        foreach (Func<T, CancellationToken, Task> handler in handlers)
        {
            try
            {
                await handler(item, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count == 1)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failures[0]);
        }

        if (failures.Count > 1)
        {
            throw new AggregateException(
                $"{failures.Count} subscribers failed: {string.Join("; ", failures.Select(failure => failure.Message))}", failures);
        }
    }

    private async Task<PullRequestLedger> LedgerAsync(CancellationToken cancellationToken)
    {
        if (_ledger is null)
        {
            PullRequestLedger read = await _file.ReadAsync(cancellationToken).ConfigureAwait(false);

            read.Forget(_clock.UtcNow - ClosedRetention);
            _ledger = read;
        }

        return _ledger;
    }

    private sealed class Subscription(Action remove) : IDisposable
    {
        public void Dispose() => remove();
    }
}
