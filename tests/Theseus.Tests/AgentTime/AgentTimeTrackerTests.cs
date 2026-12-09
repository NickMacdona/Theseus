using Theseus.Core.AgentTime;
using Theseus.Core.Domain;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.AgentTime;

/// <summary>The tracker over the real follower and synthetic transcript files.</summary>
[TestFixture]
public class AgentTimeTrackerTests
{
    private const string Builder1 = "a1a1a1a1a1a1a1a1a";
    private const string Builder2 = "b2b2b2b2b2b2b2b2b";
    private const string Reader = "c3c3c3c3c3c3c3c3c";
    private const string Nested = "d4d4d4d4d4d4d4d4d";

    private TimeBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new TimeBed();

    [TearDown]
    public async Task TearDown() => await _bed.DisposeAsync();

    [Test]
    public async Task Refresh_CountsTwoParallelBuildersInFullBesideTheirParentAndNotTheReader()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.ToolResult(60), TimeLines.TurnDuration(60, 60));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder1, null, true,
            TimeLines.Prompt(0), TimeLines.Assistant(2, ("Write", "<root>/one.cs", null)), TimeLines.ToolResult(60));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder2, null, true,
            TimeLines.Prompt(0), TimeLines.Assistant(2, ("Bash", null, "dotnet test")), TimeLines.ToolResult(60));
        _bed.WriteSubAgent(TimeBed.SessionA, Reader, null, true,
            TimeLines.Prompt(0), TimeLines.Assistant(2, ("Grep", null, null)), TimeLines.ToolResult(60));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(3 * 3600), "the parent and both builders, each in full");
        Assert.That(figures.Measuring, Is.False);
        Assert.That(figures.Sources.Select(source => (source.Source.AgentId, source.Source.Counted, source.Seconds)), Is.EquivalentTo(new[]
        {
            ((string?)null, true, 3600d), (Builder1, true, 3600d), (Builder2, true, 3600d), (Reader, false, 3600d),
        }));
        Assert.That(figures.Sources.Single(source => source.Source.AgentId == Builder1).Source.Why,
            Is.EqualTo("wrote a file: Write <root>/one.cs"));
        Assert.That(figures.Sources.Single(source => source.Source.AgentId == Reader).Source.Why,
            Is.EqualTo(AgentTimeRules.NotCountedReason));
    }

    [Test]
    public async Task Refresh_ClassifiesANestedWorkflowAgentByWhatItDid()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(30, 30));
        _bed.WriteSubAgent(TimeBed.SessionA, Reader, null, true, TimeLines.Prompt(0), TimeLines.Assistant(30, ("Read", "<root>/a.cs", null)));
        _bed.WriteSubAgent(TimeBed.SessionA, Nested, Path.Combine("workflows", "build-it"), true,
            TimeLines.Prompt(5), TimeLines.Assistant(6, ("Edit", "<root>/a.cs", null)), TimeLines.ToolResult(15));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));
        MeasuredSource nested = figures.Sources.Single(source => source.Source.AgentId == Nested).Source;

        Assert.That((nested.Counted, nested.Group), Is.EqualTo((true, "workflows/build-it")));
        Assert.That(figures.Sources.Single(source => source.Source.AgentId == Reader).Source.Counted, Is.False);
        Assert.That(figures.AgentTotalSeconds, Is.EqualTo((30 + 10) * 60));
    }

    [Test]
    public async Task Refresh_MeasuresTheCardsEarlierSessionsFromTheRunLog()
    {
        _bed.AddRun(TimeBed.Card, TimeBed.SessionB, TimeLines.At(-1));
        _bed.AddRun(TimeBed.Card, TimeBed.SessionA, TimeLines.At(99));
        _bed.WriteSession(TimeBed.SessionB, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(20, 20));
        _bed.WriteSubAgent(TimeBed.SessionB, Builder1, null, true, TimeLines.Prompt(2), TimeLines.Assistant(3, ("Edit", "<root>/a.cs", null)), TimeLines.ToolResult(12));
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(100), TimeLines.Assistant(101), TimeLines.TurnDuration(105, 5));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo((20 + 10 + 5) * 60));
        Assert.That(figures.Sources.Where(source => !source.Source.IsSubAgent).Select(source => source.Source.SessionId),
            Is.EqualTo(new[] { TimeBed.SessionB, TimeBed.SessionA }));
    }

    [Test]
    public async Task Refresh_DoesNotCountWhatAForkInheritedFromItsParent()
    {
        _bed.AddRun(TimeBed.Card, TimeBed.SessionA, TimeLines.At(100));
        _bed.WriteSession(TimeBed.SessionA,
            TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(40, 40),
            TimeLines.Prompt(100.5), TimeLines.Assistant(101), TimeLines.TurnDuration(108.5, 8));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(8 * 60));
    }

    [Test]
    public async Task Refresh_OfARunRecordedAsAForkCountsNothingStampedBeforeItStarted()
    {
        _bed.AddRun(TimeBed.Card, TimeBed.SessionA, TimeLines.At(100), forkedFromSessionId: TimeBed.SessionB);
        _bed.WriteSession(TimeBed.SessionA,
            TimeLines.Prompt(99.5), TimeLines.Assistant(99.6), TimeLines.TurnDuration(99.9, 0.4),
            TimeLines.Prompt(100.5), TimeLines.Assistant(101), TimeLines.TurnDuration(108.5, 8));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(8 * 60), "the parent's turn half a minute before the fork is the parent's time");
    }

    [Test]
    public async Task Refresh_OfAFirstRunRecordedWithoutTheForkFactStillAllowsAMinuteBeforeItsStart()
    {
        _bed.AddRun(TimeBed.Card, TimeBed.SessionA, TimeLines.At(100));
        _bed.WriteSession(TimeBed.SessionA,
            TimeLines.Prompt(99.5), TimeLines.Assistant(99.6), TimeLines.TurnDuration(99.9, 0.4),
            TimeLines.Prompt(100.5), TimeLines.Assistant(101), TimeLines.TurnDuration(108.5, 8));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(8.4 * 60).Within(0.001));
    }

    [Test]
    public async Task Refresh_DoesNotDoubleCountLinesDeliveredAgain()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 10));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder1, null, true, TimeLines.Prompt(1), TimeLines.Assistant(2, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(9));

        double first = (await _bed.FiguresAsync(card)).AgentTotalSeconds;

        // The offsets are lost, as after a crash before they were saved: every line is delivered again.
        File.Delete(_bed.Paths.TranscriptOffsetsFile);
        TranscriptFollower again = _bed.NewFollower();
        again.Subscribe(_bed.Tracker);
        again.Follow(TimeBed.SessionA);
        TranscriptPass pass = await again.PumpAsync(CancellationToken.None);

        CardTimeFigures figures = (await _bed.Service.RefreshAsync([card], CancellationToken.None)).Single();

        Assert.That(pass.LinesDelivered, Is.EqualTo(6), "every line was delivered a second time");
        Assert.That((first, figures.AgentTotalSeconds), Is.EqualTo((18d * 60, 18d * 60)));
    }

    [Test]
    public async Task Refresh_AddsOnlyTheNewLinesOfALiveSession()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 10));
        await _bed.FiguresAsync(card);

        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(20), TimeLines.Assistant(21), TimeLines.ToolResult(26));
        CardTimeFigures running = await _bed.FiguresAsync(card);

        _bed.WriteSession(TimeBed.SessionA, TimeLines.TurnDuration(30, 10));
        CardTimeFigures ended = await _bed.FiguresAsync(card);

        Assert.That((running.AgentTotalSeconds, ended.AgentTotalSeconds), Is.EqualTo((16d * 60, 20d * 60)));
    }

    [Test]
    public async Task Refresh_TimesAnUnfinishedSubAgentToNowOnlyWhileItsLastLineIsRecent()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder1, null, false,
            TimeLines.Prompt(1), TimeLines.Assistant(2, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(11));

        _bed.Clock.UtcNow = TimeLines.At(16);
        SourceFigure recent = (await _bed.FiguresAsync(card)).Sources.Single(source => source.Source.IsSubAgent);

        _bed.Clock.UtcNow = TimeLines.At(11 + (3 * 24 * 60));
        SourceFigure crashed = (await _bed.FiguresAsync(card)).Sources.Single(source => source.Source.IsSubAgent);

        Assert.That((recent.Source.Running, recent.Seconds), Is.EqualTo((true, 15d * 60)), "five minutes after its last line it runs to now");
        Assert.That((crashed.Source.Running, crashed.Seconds), Is.EqualTo((false, 10d * 60)), "days later it ends at its last line");
    }

    [Test]
    public async Task Refresh_EndsAFinishedSubAgentAtItsLastLine()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder1, null, true,
            TimeLines.Prompt(1), TimeLines.Assistant(2, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(11));
        _bed.Clock.UtcNow = TimeLines.At(13);

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.Sources.Single(source => source.Source.IsSubAgent).Seconds, Is.EqualTo(10 * 60));
    }

    [Test]
    public async Task Refresh_ShowsMeasuringUntilTheFirstCatchUpCompletes()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.AddRun(TimeBed.Card, TimeBed.SessionB, TimeLines.At(-1));
        _bed.WriteSession(TimeBed.SessionB, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(20, 20));
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(100), TimeLines.Assistant(101), TimeLines.TurnDuration(105, 5));

        CardMeasureSnapshot before = await QueuedAsync(card);
        await _bed.Tracker.WhenIdleAsync();
        CardTimeFigures after = (await _bed.Service.RefreshAsync([card], CancellationToken.None)).Single();

        Assert.That((before.Measuring, before.SessionsToMeasure), Is.EqualTo((true, 2)));
        Assert.That((after.Measuring, after.Progress, after.AgentTotalSeconds), Is.EqualTo((false, string.Empty, 25d * 60)));
    }

    [Test]
    public async Task Refresh_KeepsWhatWasMeasuredWithoutReadingASettledSessionAgain()
    {
        _bed.AddRun(TimeBed.Card, TimeBed.SessionB, TimeLines.At(-1));
        _bed.WriteSession(TimeBed.SessionB, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(20, 20));
        _bed.WriteSubAgent(TimeBed.SessionB, Builder1, null, true, TimeLines.Prompt(2), TimeLines.Assistant(3, ("Edit", "<root>/a.cs", null)), TimeLines.ToolResult(12));
        Workstream card = TimeBed.CardOf(TimeBed.Card, null);
        await _bed.FiguresAsync(card);

        // A new run of the application, with the earlier session's transcript gone.
        File.Delete(_bed.TranscriptPath(TimeBed.SessionB));
        TranscriptFollower follower = _bed.NewFollower();
        AgentTimeTracker tracker = _bed.NewTracker(follower);
        await tracker.SyncAsync([new TrackedCard(TimeBed.Card, null)], _bed.Runs.Read, CancellationToken.None);
        await tracker.WhenIdleAsync();
        CardMeasureSnapshot snapshot = tracker.Snapshot(TimeBed.Card, _bed.Clock.UtcNow, toNow: true)!;

        Assert.That(snapshot.Measuring, Is.False);
        Assert.That(snapshot.Sources.Sum(source => TimeArithmetic.Seconds(source.Spans)), Is.EqualTo(30 * 60));
        Assert.That(snapshot.Sources.Single(source => source.IsSubAgent).Why, Is.EqualTo("wrote a file: Edit <root>/a.cs"));
    }

    [Test]
    public async Task Refresh_StillCountsASessionAfterTheCardMovesOnToAnother()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 10));
        await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        _bed.AddRun(TimeBed.Card, TimeBed.SessionB, TimeLines.At(49));
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(20), TimeLines.Assistant(21), TimeLines.TurnDuration(25, 5));
        _bed.WriteSession(TimeBed.SessionB, TimeLines.Prompt(50), TimeLines.Assistant(51), TimeLines.TurnDuration(52, 2));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionB));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo((10 + 5 + 2) * 60),
            "the lines the first session gained after the pump last read it are measured when it stops being current");
    }

    [Test]
    public async Task Pump_LinesDeliveredWhileACatchUpIsStillOwedAreHeldAndCountedOnce()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 10));
        BlockedFollower blocked = new(_bed.Follower);
        AgentTimeTracker tracker = _bed.NewTracker(blocked);
        _bed.Follower.Subscribe(tracker);
        _bed.Follower.Follow(TimeBed.SessionA);

        await tracker.SyncAsync([new TrackedCard(TimeBed.Card, TimeBed.SessionA)], _bed.Runs.Read, CancellationToken.None);
        await _bed.Follower.PumpAsync(CancellationToken.None);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(20), TimeLines.Assistant(21), TimeLines.TurnDuration(25, 5));
        await _bed.Follower.PumpAsync(CancellationToken.None);
        double held = Seconds(tracker);

        blocked.Release();
        await tracker.WhenIdleAsync();
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(30), TimeLines.Assistant(31), TimeLines.TurnDuration(32, 2));
        await _bed.Follower.PumpAsync(CancellationToken.None);

        Assert.That((held, Seconds(tracker)), Is.EqualTo((0d, 17d * 60)));
    }

    [Test]
    public async Task Pump_ATranscriptThatWasReplacedIsMeasuredAgainFromItsStart()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 10));
        await _bed.FiguresAsync(card);
        string path = _bed.TranscriptPath(TimeBed.SessionA);
        DateTime measured = File.GetLastWriteTimeUtc(path);

        File.WriteAllText(path,
            string.Concat(new[] { TimeLines.Prompt(40), TimeLines.Assistant(41), TimeLines.TurnDuration(44, 4) }.Select(line => line + "\n")));
        // The new transcript is often the old one's length, and a rewrite inside one tick of the file
        // system's clock keeps its time, and the follower takes an unchanged length and time as an unchanged file.
        File.SetLastWriteTimeUtc(path, measured.AddSeconds(1));
        CardTimeFigures figures = await _bed.FiguresAsync(card);

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(4 * 60));
    }

    [Test]
    public async Task Refresh_ReadsTheRunLogOnlyWhenTheBoardChanged()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1));

        await _bed.Service.RefreshAsync([card], CancellationToken.None);
        await _bed.Service.RefreshAsync([card], CancellationToken.None);
        await _bed.Service.RefreshAsync([card], CancellationToken.None);

        Assert.That(_bed.Runs.Reads, Is.EqualTo(1));
    }

    [Test]
    public async Task Refresh_KeepsAggregatesNotLines()
    {
        List<string> lines = [TimeLines.Prompt(0)];

        for (int index = 1; index <= 400; index++)
        {
            lines.Add(TimeLines.Assistant(index * 0.1, ("Read", "<root>/file.cs", null)));
            lines.Add(TimeLines.ToolResult((index * 0.1) + 0.05));
        }

        lines.Add(TimeLines.TurnDuration(41, 41));
        _bed.WriteSession(TimeBed.SessionA, [.. lines]);

        await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        long stored = new FileInfo(Path.Combine(_bed.Paths.CardsRoot, TimeBed.Card, AgentTimeTracker.Section + ".json")).Length;

        Assert.That(stored, Is.LessThan(1500), "one turn of 802 lines is one stretch");
    }

    [Test]
    public async Task DisposeAsync_CancelsTheCatchUpInProgressAndReturnsOnlyOnceItHasStopped()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 10));
        BlockedFollower blocked = new(_bed.Follower);
        AgentTimeTracker tracker = _bed.NewTracker(blocked);

        await tracker.SyncAsync([new TrackedCard(TimeBed.Card, TimeBed.SessionA)], _bed.Runs.Read, CancellationToken.None);
        await blocked.Entered;
        await tracker.DisposeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(blocked.Cancelled, Is.True, "the replay was cancelled, not left to run");
            Assert.That(tracker.WhenIdleAsync().IsCompleted, Is.True);
            Assert.That(tracker.TakeFailures(), Is.Empty, "stopping is not a failure to measure");
        });
    }

    [Test]
    public async Task SyncAsync_RefusesOnceTheTrackerIsDisposed()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1));
        AgentTimeTracker tracker = _bed.NewTracker(_bed.Follower);
        await tracker.DisposeAsync();

        Assert.That(
            async () => await tracker.SyncAsync([new TrackedCard(TimeBed.Card, TimeBed.SessionA)], _bed.Runs.Read, CancellationToken.None),
            Throws.InstanceOf<ObjectDisposedException>());
    }

    private double Seconds(AgentTimeTracker tracker) =>
        tracker.Snapshot(TimeBed.Card, _bed.Clock.UtcNow, toNow: true)!.Sources.Sum(source => TimeArithmetic.Seconds(source.Spans));

    private async Task<CardMeasureSnapshot> QueuedAsync(Workstream card)
    {
        // Held back by a tracker that has been told of the card but whose follower cannot be reached yet.
        BlockedFollower blocked = new(_bed.Follower);
        AgentTimeTracker tracker = _bed.NewTracker(blocked);

        await tracker.SyncAsync([new TrackedCard(card.Key, card.LastSessionId)], _bed.Runs.Read, CancellationToken.None);
        CardMeasureSnapshot snapshot = tracker.Snapshot(card.Key, _bed.Clock.UtcNow, toNow: true)!;
        blocked.Release();
        await tracker.WhenIdleAsync();

        return snapshot;
    }

    private sealed class BlockedFollower(ITranscriptFollower inner) : ITranscriptFollower
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public bool Cancelled { get; private set; }

        public void Release() => _released.SetResult();

        public void Follow(string sessionId) => inner.Follow(sessionId);

        public void Unfollow(string sessionId) => inner.Unfollow(sessionId);

        public void Subscribe(ITranscriptObserver observer) => inner.Subscribe(observer);

        public Task<TranscriptPass> PumpAsync(CancellationToken cancellationToken) => inner.PumpAsync(cancellationToken);

        public async Task ReplayAsync(string sessionId, ITranscriptObserver observer, IProgress<long>? progress, CancellationToken cancellationToken)
        {
            _entered.TrySetResult();

            try
            {
                await _released.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled = true;

                throw;
            }

            await inner.ReplayAsync(sessionId, observer, progress, cancellationToken);
        }
    }
}
