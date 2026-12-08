using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Refresh;

namespace Theseus.Tests.Refresh;

[TestFixture]
public class RefreshPipelineTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private FakeClock _clock = null!;
    private FakeDispatcher _dispatcher = null!;
    private FakeSurface _surface = null!;
    private List<string> _snapshots = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeClock { UtcNow = Start };
        _dispatcher = new FakeDispatcher();
        _surface = new FakeSurface(_dispatcher);
        _snapshots = [];
    }

    [Test]
    public async Task Request_TakesTheSnapshotOnTheDispatcherWithTheReason()
    {
        bool onDispatcher = false;
        await using RefreshPipeline pipeline = new([new Participant("one")],
            reason =>
            {
                onDispatcher = _dispatcher.IsRunning;
                _snapshots.Add(reason);

                return Snapshot();
            },
            _surface, _dispatcher, _clock);

        pipeline.Request("the registry changed");
        await pipeline.WhenIdleAsync();

        Assert.That(_snapshots, Is.EqualTo(new[] { "the registry changed" }));
        Assert.That(onDispatcher, Is.True);
    }

    [Test]
    public async Task Request_GathersOffTheDispatcherAndAppliesOnIt()
    {
        bool gatheredOnDispatcher = true;
        bool appliedOnDispatcher = false;
        Participant participant = new("one")
        {
            OnGather = () => gatheredOnDispatcher = _dispatcher.IsRunning,
            Apply = surface => appliedOnDispatcher = _dispatcher.IsRunning,
        };
        await using RefreshPipeline pipeline = Pipeline(participant);

        pipeline.Request("test");
        await pipeline.WhenIdleAsync();

        Assert.That(gatheredOnDispatcher, Is.False);
        Assert.That(appliedOnDispatcher, Is.True);
    }

    [Test]
    public async Task Request_HandsEveryParticipantTheSameSnapshot()
    {
        BoardSnapshot taken = Snapshot();
        Participant one = new("one");
        Participant two = new("two");
        await using RefreshPipeline pipeline = new([one, two], _ => taken, _surface, _dispatcher, _clock);

        pipeline.Request("test");
        await pipeline.WhenIdleAsync();

        Assert.That(one.Seen, Is.EqualTo(new[] { taken }));
        Assert.That(two.Seen, Is.EqualTo(new[] { taken }));
    }

    [Test]
    public async Task Request_AppliesInRegistrationOrderWhateverOrderTheGathersFinishIn()
    {
        TaskCompletionSource slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Participant first = new("first") { Hold = slow.Task, Apply = surface => surface.Notice("first") };
        Participant second = new("second") { Apply = surface => surface.Notice("second") };
        await using RefreshPipeline pipeline = Pipeline(first, second);

        pipeline.Request("test");
        await second.Gathered.Task;
        slow.SetResult();
        await pipeline.WhenIdleAsync();

        Assert.That(_surface.Notices, Is.EqualTo(new[] { "first", "second" }));
    }

    [Test]
    public async Task Request_GathersParticipantsConcurrently()
    {
        TaskCompletionSource bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int started = 0;
        Action arrive = () =>
        {
            if (Interlocked.Increment(ref started) == 2)
            {
                bothStarted.SetResult();
            }
        };
        Participant one = new("one") { OnGather = arrive, Hold = bothStarted.Task };
        Participant two = new("two") { OnGather = arrive, Hold = bothStarted.Task };
        await using RefreshPipeline pipeline = Pipeline(one, two);

        pipeline.Request("test");
        Task idle = pipeline.WhenIdleAsync();
        Task finished = await Task.WhenAny(idle, Task.Delay(TimeSpan.FromSeconds(10)));

        Assert.That(finished, Is.SameAs(idle),
            "each gather waits for the other to start, so a serial pipeline never finishes");
    }

    [Test]
    public async Task Request_DuringARunSchedulesExactlyOneMore()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Participant participant = new("one") { Hold = release.Task };
        await using RefreshPipeline pipeline = Pipeline(participant);

        pipeline.Request("first");
        await participant.Started.Task;
        pipeline.Request("second");
        pipeline.Request("third");
        pipeline.Request("fourth");
        release.SetResult();
        await pipeline.WhenIdleAsync();

        Assert.That(_snapshots, Is.EqualTo(new[] { "first", "fourth" }));
        Assert.That(participant.Seen, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Request_NeverRunsTwoAtOnce()
    {
        int inFlight = 0;
        int most = 0;
        Participant participant = new("one")
        {
            OnGather = () =>
            {
                most = Math.Max(most, Interlocked.Increment(ref inFlight));
                Thread.Sleep(5);
                Interlocked.Decrement(ref inFlight);
            },
        };
        await using RefreshPipeline pipeline = Pipeline(participant);

        for (int index = 0; index < 50; index++)
        {
            pipeline.Request($"burst {index}");
        }

        await pipeline.WhenIdleAsync();

        Assert.That(most, Is.EqualTo(1));
    }

    [Test]
    public async Task Request_AfterARunHasFinishedRunsAgain()
    {
        Participant participant = new("one");
        await using RefreshPipeline pipeline = Pipeline(participant);

        pipeline.Request("first");
        await pipeline.WhenIdleAsync();
        pipeline.Request("second");
        await pipeline.WhenIdleAsync();

        Assert.That(_snapshots, Is.EqualTo(new[] { "first", "second" }));
    }

    [Test]
    public async Task Request_SkipsAParticipantUntilItsMinimumIntervalHasPassed()
    {
        Participant slow = new("slow") { MinimumInterval = TimeSpan.FromMinutes(1) };
        Participant always = new("always");
        await using RefreshPipeline pipeline = Pipeline(slow, always);

        pipeline.Request("first");
        await pipeline.WhenIdleAsync();
        _clock.UtcNow = Start.AddSeconds(59);
        pipeline.Request("too soon");
        await pipeline.WhenIdleAsync();

        Assert.That(slow.Seen, Has.Count.EqualTo(1));
        Assert.That(always.Seen, Has.Count.EqualTo(2));

        _clock.UtcNow = Start.AddSeconds(60);
        pipeline.Request("due");
        await pipeline.WhenIdleAsync();

        Assert.That(slow.Seen, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Request_LeavesWhatASkippedParticipantShowedLastTime()
    {
        CardFacetBoard facets = new();
        FacetSurface surface = new(facets);
        Participant slow = new("slow")
        {
            MinimumInterval = TimeSpan.FromMinutes(1),
            Apply = board => board.SetFacet("card-one", CardFacet.Badge("slow.badge", 1, "shown")),
        };
        await using RefreshPipeline pipeline = new([slow], Take, surface, _dispatcher, _clock);

        pipeline.Request("first");
        await pipeline.WhenIdleAsync();
        pipeline.Request("too soon");
        await pipeline.WhenIdleAsync();

        Assert.That(facets.For("card-one", CardFacetKind.Badge), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Request_AppliesTheOthersAndNoticesTheOneThatFailedToGather()
    {
        Participant broken = new("broken") { GatherFailure = new InvalidOperationException("the source is down") };
        Participant healthy = new("healthy") { Apply = surface => surface.SetFacet("card-one", CardFacet.Badge("ok", 1, "ok")) };
        await using RefreshPipeline pipeline = Pipeline(broken, healthy);

        pipeline.Request("test");
        await pipeline.WhenIdleAsync();

        Assert.That(_surface.Facets, Is.EqualTo(new[] { "card-one/ok" }));
        Assert.That(_surface.Notices, Is.EqualTo(new[] { "Could not refresh broken: the source is down" }));
    }

    [Test]
    public async Task Request_AppliesTheOthersAndNoticesTheOneThatFailedToApply()
    {
        Participant broken = new("broken") { Apply = _ => throw new InvalidOperationException("bad state") };
        Participant healthy = new("healthy") { Apply = surface => surface.SetFacet("card-one", CardFacet.Badge("ok", 1, "ok")) };
        await using RefreshPipeline pipeline = Pipeline(broken, healthy);

        pipeline.Request("test");
        await pipeline.WhenIdleAsync();

        Assert.That(_surface.Facets, Is.EqualTo(new[] { "card-one/ok" }));
        Assert.That(_surface.Notices, Is.EqualTo(new[] { "Could not refresh broken: bad state" }));
    }

    [Test]
    public async Task Request_RetriesAFailedParticipantOnTheNextRunWhateverItsInterval()
    {
        Participant flaky = new("flaky")
        {
            MinimumInterval = TimeSpan.FromHours(1),
            GatherFailure = new InvalidOperationException("not yet"),
        };
        await using RefreshPipeline pipeline = Pipeline(flaky);

        pipeline.Request("first");
        await pipeline.WhenIdleAsync();
        flaky.GatherFailure = null;
        pipeline.Request("second");
        await pipeline.WhenIdleAsync();

        Assert.That(flaky.Seen, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Request_NoticesASnapshotThatThrowsAndStillServesTheNextRequest()
    {
        bool fail = true;
        Participant participant = new("one");
        await using RefreshPipeline pipeline = new([participant],
            _ => fail ? throw new InvalidOperationException("the board file is locked") : Snapshot(),
            _surface, _dispatcher, _clock);

        pipeline.Request("first");
        await pipeline.WhenIdleAsync();
        fail = false;
        pipeline.Request("second");
        await pipeline.WhenIdleAsync();

        Assert.That(_surface.Notices, Is.EqualTo(new[] { "The board could not be refreshed: the board file is locked" }));
        Assert.That(participant.Seen, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task DisposeAsync_CancelsAGatherUnderWayAndAppliesNothing()
    {
        Participant participant = new("one") { WaitForCancellation = true, Apply = surface => surface.Notice("applied") };
        RefreshPipeline pipeline = Pipeline(participant);

        pipeline.Request("test");
        await participant.Started.Task;
        await pipeline.DisposeAsync();

        Assert.That(participant.SawCancellation, Is.True);
        Assert.That(_surface.Notices, Is.Empty, "a cancelled run is neither applied nor reported as a failure");
    }

    [Test]
    public async Task DisposeAsync_DropsTheRunThatWasScheduledBehindTheCurrentOne()
    {
        Participant participant = new("one") { WaitForCancellation = true };
        RefreshPipeline pipeline = Pipeline(participant);

        pipeline.Request("first");
        await participant.Started.Task;
        pipeline.Request("second");
        await pipeline.DisposeAsync();

        Assert.That(_snapshots, Is.EqualTo(new[] { "first" }));
    }

    [Test]
    public async Task Request_AfterDisposeDoesNothing()
    {
        RefreshPipeline pipeline = Pipeline(new Participant("one"));
        await pipeline.DisposeAsync();

        pipeline.Request("late");
        await pipeline.WhenIdleAsync();

        Assert.That(_snapshots, Is.Empty);
    }

    private RefreshPipeline Pipeline(params IRefreshParticipant[] participants) =>
        new(participants, Take, _surface, _dispatcher, _clock);

    private BoardSnapshot Take(string reason)
    {
        _snapshots.Add(reason);

        return Snapshot();
    }

    private BoardSnapshot Snapshot() => new([], [], _clock.UtcNow);

    private sealed class FakeClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }

    /// <summary>Runs each action inline, one at a time, and knows whether it is inside one.</summary>
    private sealed class FakeDispatcher : IUiDispatcher
    {
        private readonly Lock _gate = new();
        private readonly AsyncLocal<bool> _running = new();

        public bool IsRunning => _running.Value;

        public Task InvokeAsync(Action action, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled(cancellationToken);
            }

            lock (_gate)
            {
                _running.Value = true;

                try
                {
                    action();

                    return Task.CompletedTask;
                }
                catch (Exception exception)
                {
                    return Task.FromException(exception);
                }
                finally
                {
                    _running.Value = false;
                }
            }
        }
    }

    private sealed class FakeSurface(FakeDispatcher dispatcher) : IBoardSurface
    {
        public List<string> Notices { get; } = [];

        public List<string> Facets { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet)
        {
            Assert.That(dispatcher.IsRunning, Is.True, "the surface is only for the UI thread");
            Facets.Add($"{cardKey}/{facet.Slot}");
        }

        public void ClearFacet(string cardKey, string slot) => Facets.Remove($"{cardKey}/{slot}");

        public void Notice(string text)
        {
            Assert.That(dispatcher.IsRunning, Is.True, "the surface is only for the UI thread");
            Notices.Add(text);
        }
    }

    private sealed class FacetSurface(CardFacetBoard facets) : IBoardSurface
    {
        public void SetFacet(string cardKey, CardFacet facet) => facets.Set(cardKey, facet);

        public void ClearFacet(string cardKey, string slot) => facets.Clear(cardKey, slot);

        public void Notice(string text)
        {
        }
    }

    private sealed class Participant(string name) : IRefreshParticipant
    {
        public string Name => name;

        public TimeSpan MinimumInterval { get; init; } = TimeSpan.Zero;

        public Action? OnGather { get; init; }

        public Task? Hold { get; init; }

        public Exception? GatherFailure { get; set; }

        public bool WaitForCancellation { get; init; }

        public Action<IBoardSurface> Apply { get; init; } = _ => { };

        public List<BoardSnapshot> Seen { get; } = [];

        public bool SawCancellation { get; private set; }

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Gathered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
        {
            lock (Seen)
            {
                Seen.Add(snapshot);
            }

            Started.TrySetResult();
            OnGather?.Invoke();

            if (WaitForCancellation)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    SawCancellation = true;

                    throw;
                }
            }

            if (Hold is not null)
            {
                await Hold;
            }

            if (GatherFailure is not null)
            {
                throw GatherFailure;
            }

            Gathered.TrySetResult();

            return Apply;
        }
    }
}
