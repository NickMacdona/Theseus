using Theseus.Core.Abstractions;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Refresh;

/// <summary>
/// The single route by which features refresh the board. One run at a time: a request during a run
/// schedules exactly one more. Each run takes a snapshot on the UI thread, lets every participant
/// that is due gather concurrently off it, then applies what they returned on the UI thread in
/// registration order. Add behaviour by registering an <see cref="IRefreshParticipant"/>, not by
/// adding steps here.
/// </summary>
public sealed class RefreshPipeline : IAsyncDisposable
{
    private readonly IReadOnlyList<IRefreshParticipant> _participants;
    private readonly Func<string, BoardSnapshot> _snapshot;
    private readonly IBoardSurface _surface;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISystemClock _clock;
    private readonly Dictionary<IRefreshParticipant, DateTimeOffset> _lastGather = [];
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _gate = new();
    private Task _loop = Task.CompletedTask;
    private bool _running;
    private string? _pendingReason;
    private bool _disposed;

    /// <param name="snapshot">
    /// Called on the UI thread at the start of each run with the reason for it. Whatever must happen
    /// on the UI thread before participants gather happens here.
    /// </param>
    public RefreshPipeline(
        IReadOnlyList<IRefreshParticipant> participants,
        Func<string, BoardSnapshot> snapshot,
        IBoardSurface surface,
        IUiDispatcher dispatcher,
        ISystemClock clock)
    {
        _participants = participants;
        _snapshot = snapshot;
        _surface = surface;
        _dispatcher = dispatcher;
        _clock = clock;
    }

    /// <summary>Asks for a refresh. Returns at once; safe from any thread.</summary>
    public void Request(string reason)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_running)
            {
                _pendingReason = reason;

                return;
            }

            _running = true;
            _loop = Task.Run(() => RunLoopAsync(reason));
        }
    }

    /// <summary>Completes when no run is under way and none is scheduled.</summary>
    public Task WhenIdleAsync()
    {
        lock (_gate)
        {
            return _loop;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Task loop;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _pendingReason = null;
            loop = _loop;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        await loop.ConfigureAwait(false);
        _stopping.Dispose();
    }

    private async Task RunLoopAsync(string reason)
    {
        string? next = reason;

        while (next is not null)
        {
            try
            {
                await RunOnceAsync(next, _stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                TheseusLog.Error(exception, "The refresh asked for by {Reason} failed outside any participant", next);
                await ReportAsync($"The board could not be refreshed: {exception.Message}").ConfigureAwait(false);
            }

            lock (_gate)
            {
                next = _stopping.IsCancellationRequested ? null : _pendingReason;
                _pendingReason = null;

                if (next is null)
                {
                    _running = false;
                }
            }
        }
    }

    private async Task RunOnceAsync(string reason, CancellationToken cancellationToken)
    {
        BoardSnapshot? snapshot = null;

        await _dispatcher.InvokeAsync(() => snapshot = _snapshot(reason), cancellationToken).ConfigureAwait(false);

        DateTimeOffset now = _clock.UtcNow;
        List<IRefreshParticipant> due = [.. _participants.Where(participant => IsDue(participant, now))];

        if (due.Count == 0)
        {
            return;
        }

        Gathered[] gathered = await Task.WhenAll(due.Select(participant =>
            Task.Run(() => GatherAsync(participant, snapshot!, now, cancellationToken), cancellationToken)))
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        await _dispatcher.InvokeAsync(() => Apply(gathered), cancellationToken).ConfigureAwait(false);
    }

    private bool IsDue(IRefreshParticipant participant, DateTimeOffset now) =>
        !_lastGather.TryGetValue(participant, out DateTimeOffset last) || now - last >= participant.MinimumInterval;

    private async Task<Gathered> GatherAsync(
        IRefreshParticipant participant, BoardSnapshot snapshot, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, cancellationToken).ConfigureAwait(false);

            lock (_gate)
            {
                _lastGather[participant] = now;
            }

            return new Gathered(participant, apply, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // One participant failing must not cost the others their refresh. It is reported on the
            // board in Apply and tried again on the next run.
            TheseusLog.Error(exception, "The refresh participant {Participant} failed while gathering", participant.Name);

            return new Gathered(participant, null, exception);
        }
    }

    private void Apply(IReadOnlyList<Gathered> gathered)
    {
        List<string> failures = [];

        foreach (Gathered result in gathered)
        {
            if (result.Failure is not null)
            {
                failures.Add($"{result.Participant.Name}: {result.Failure.Message}");

                continue;
            }

            try
            {
                result.Apply!(_surface);
            }
            catch (Exception exception)
            {
                TheseusLog.Error(exception, "The refresh participant {Participant} failed while applying", result.Participant.Name);
                failures.Add($"{result.Participant.Name}: {exception.Message}");
            }
        }

        if (failures.Count > 0)
        {
            _surface.Notice($"Could not refresh {string.Join("; ", failures)}");
        }
    }

    private async Task ReportAsync(string text)
    {
        try
        {
            await _dispatcher.InvokeAsync(() => _surface.Notice(text), _stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
    }

    private sealed record Gathered(IRefreshParticipant Participant, Action<IBoardSurface>? Apply, Exception? Failure);
}
