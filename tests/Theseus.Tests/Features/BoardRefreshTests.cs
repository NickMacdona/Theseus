using Theseus.App.Features;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Refresh;

namespace Theseus.Tests.Features;

[TestFixture]
public class BoardRefreshTests
{
    private static readonly TimeSpan Never = Timeout.InfiniteTimeSpan;

    private List<string> _order = null!;
    private Counting _participant = null!;

    [SetUp]
    public void SetUp()
    {
        _order = [];
        _participant = new Counting(_order);
    }

    [Test]
    public async Task RequestWithBoard_RefreshesTheBoardBeforeTheParticipantsGather()
    {
        await using BoardRefresh refresh = Create(Never);
        refresh.Start([_participant]);

        refresh.RequestWithBoard("the sessions registry changed");
        await refresh.WhenIdleAsync();

        Assert.That(_order, Is.EqualTo(new[] { "board", "gather" }));
    }

    [Test]
    public async Task Request_RunsTheParticipantsWithoutRefreshingTheBoard()
    {
        await using BoardRefresh refresh = Create(Never);
        refresh.Start([_participant]);

        refresh.Request("a feature changed something");
        await refresh.WhenIdleAsync();

        Assert.That(_order, Is.EqualTo(new[] { "gather" }));
    }

    [Test]
    public async Task BoardRefreshed_RunsTheParticipantsOnceWithoutRefreshingTheBoardAgain()
    {
        await using BoardRefresh refresh = Create(Never);
        refresh.Start([_participant]);

        refresh.BoardRefreshed();
        await refresh.WhenIdleAsync();

        Assert.That(_order, Is.EqualTo(new[] { "gather" }));
    }

    [Test]
    public async Task RequestWithBoard_DoesNotAskAgainForTheBoardRefreshItRanItself()
    {
        BoardRefresh? refresh = null;
        refresh = new BoardRefresh(
            () =>
            {
                _order.Add("board");
                refresh!.BoardRefreshed();
            },
            () => [], () => [], new Surface(), new Inline(), new Clock(), Never);
        refresh.Start([_participant]);

        refresh.RequestWithBoard("the sessions registry changed");
        await refresh.WhenIdleAsync();
        await refresh.DisposeAsync();

        Assert.That(_order, Is.EqualTo(new[] { "board", "gather" }), "the board telling the pipeline it refreshed must not loop");
    }

    [Test]
    public async Task Start_RunsTheParticipantsOnATimer()
    {
        await using BoardRefresh refresh = Create(TimeSpan.FromMilliseconds(20));
        refresh.Start([_participant]);

        await _participant.Reached(3).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(_order, Does.Not.Contain("board"), "the timer does not re-read the board");
    }

    [Test]
    public async Task Request_BeforeStartThrowsSayingWhy()
    {
        await using BoardRefresh refresh = Create(Never);

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => refresh.Request("too early"))!;

        Assert.That(thrown.Message, Does.Contain("before the board refresh was started"));
    }

    [Test]
    public async Task Start_ThrowsWhenCalledTwice()
    {
        await using BoardRefresh refresh = Create(Never);
        refresh.Start([]);

        Assert.Throws<InvalidOperationException>(() => refresh.Start([]));
    }

    [Test]
    public async Task DisposeAsync_StopsTheTimer()
    {
        BoardRefresh refresh = Create(TimeSpan.FromMilliseconds(10));
        refresh.Start([_participant]);
        await _participant.Reached(1).WaitAsync(TimeSpan.FromSeconds(10));

        await refresh.DisposeAsync();
        int after = _participant.Count;
        await Task.Delay(100);

        Assert.That(_participant.Count, Is.EqualTo(after));
    }

    private BoardRefresh Create(TimeSpan period) =>
        new(() => _order.Add("board"), () => [], () => [], new Surface(), new Inline(), new Clock(), period);

    private sealed class Clock : ISystemClock
    {
        public DateTimeOffset UtcNow => new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class Inline : IUiDispatcher
    {
        public Task InvokeAsync(Action action, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled(cancellationToken);
            }

            action();

            return Task.CompletedTask;
        }
    }

    private sealed class Surface : IBoardSurface
    {
        public void SetFacet(string cardKey, CardFacet facet)
        {
        }

        public void ClearFacet(string cardKey, string slot)
        {
        }

        public void Notice(string text)
        {
        }
    }

    private sealed class Counting(List<string> order) : IRefreshParticipant
    {
        private readonly Lock _gate = new();
        private readonly List<(int Target, TaskCompletionSource Reached)> _waiting = [];
        private int _count;

        public string Name => "counting";

        public TimeSpan MinimumInterval => TimeSpan.Zero;

        public int Count => Volatile.Read(ref _count);

        public Task Reached(int target)
        {
            lock (_gate)
            {
                if (_count >= target)
                {
                    return Task.CompletedTask;
                }

                TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting.Add((target, reached));

                return reached.Task;
            }
        }

        public Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                order.Add("gather");
                _count++;

                foreach ((int target, TaskCompletionSource reached) in _waiting)
                {
                    if (_count >= target)
                    {
                        reached.TrySetResult();
                    }
                }
            }

            return Task.FromResult<Action<IBoardSurface>>(_ => { });
        }
    }
}
