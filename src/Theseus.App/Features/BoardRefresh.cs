using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.App.Features;

/// <summary>
/// Joins the board's own synchronous refresh to the pipeline the features refresh through. The
/// board's refresh runs first, on the UI thread, whenever the sessions registry changes; the timer
/// and a refresh the board has just done for itself run the participants only.
/// </summary>
internal sealed class BoardRefresh : IRefreshRequests, IAsyncDisposable
{
    public static readonly TimeSpan DefaultPeriod = TimeSpan.FromSeconds(15);

    private readonly Action _refreshBoard;
    private readonly Func<IReadOnlyList<Workstream>> _cards;
    private readonly Func<IReadOnlyList<LiveSession>> _sessions;
    private readonly IBoardSurface _surface;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISystemClock _clock;
    private readonly TimeSpan _period;
    private RefreshPipeline? _pipeline;
    private Timer? _timer;
    private int _boardRefreshDue;
    private bool _refreshingBoard;

    /// <param name="refreshBoard">The board's own refresh. Called on the UI thread.</param>
    /// <param name="cards">The workstreams on the board. Called on the UI thread.</param>
    /// <param name="sessions">The live sessions as last read. Called on the UI thread.</param>
    public BoardRefresh(
        Action refreshBoard,
        Func<IReadOnlyList<Workstream>> cards,
        Func<IReadOnlyList<LiveSession>> sessions,
        IBoardSurface surface,
        IUiDispatcher dispatcher,
        ISystemClock clock,
        TimeSpan period)
    {
        _refreshBoard = refreshBoard;
        _cards = cards;
        _sessions = sessions;
        _surface = surface;
        _dispatcher = dispatcher;
        _clock = clock;
        _period = period;
    }

    /// <exception cref="InvalidOperationException">Already started.</exception>
    public void Start(IReadOnlyList<IRefreshParticipant> participants)
    {
        if (_pipeline is not null)
        {
            throw new InvalidOperationException("The board refresh has already been started.");
        }

        _pipeline = new RefreshPipeline(participants, Snapshot, _surface, _dispatcher, _clock);
        _timer = new Timer(_ => Request("the refresh timer"), null, _period, _period);
    }

    /// <summary>Refreshes what the features show, without re-reading the board itself.</summary>
    public void Request(string reason) => Pipeline().Request(reason);

    /// <summary>Re-reads the board first, then refreshes what the features show.</summary>
    public void RequestWithBoard(string reason)
    {
        Interlocked.Exchange(ref _boardRefreshDue, 1);
        Pipeline().Request(reason);
    }

    /// <summary>
    /// Tells the pipeline the board has just refreshed itself, as it does after every user action,
    /// so the features catch up. Call on the UI thread.
    /// </summary>
    public void BoardRefreshed()
    {
        if (!_refreshingBoard)
        {
            Pipeline().Request("the board refreshed");
        }
    }

    public Task WhenIdleAsync() => Pipeline().WhenIdleAsync();

    public async ValueTask DisposeAsync()
    {
        if (_timer is not null)
        {
            await _timer.DisposeAsync().ConfigureAwait(false);
        }

        if (_pipeline is not null)
        {
            await _pipeline.DisposeAsync().ConfigureAwait(false);
        }
    }

    private BoardSnapshot Snapshot(string reason)
    {
        if (Interlocked.Exchange(ref _boardRefreshDue, 0) == 1)
        {
            _refreshingBoard = true;

            try
            {
                _refreshBoard();
            }
            finally
            {
                _refreshingBoard = false;
            }
        }

        return new BoardSnapshot(_cards(), _sessions(), _clock.UtcNow);
    }

    private RefreshPipeline Pipeline() =>
        _pipeline ?? throw new InvalidOperationException(
            "A refresh was requested before the board refresh was started. Requests are only valid once startup has finished registering modules.");
}
