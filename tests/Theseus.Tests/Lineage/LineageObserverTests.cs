using System.Text.Json.Nodes;
using Theseus.Core.Lineage;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Lineage;

[TestFixture]
public class LineageObserverTests
{
    private const string BoundaryUuid = "0f0f0f0f-1111-4222-8333-444455556666";

    private static readonly TranscriptSource Source = new(LineageBed.ParentSession, null, @"C:\claude\projects\sample\session.jsonl");

    private LineageBed _bed = null!;
    private LineageObserver _observer = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new LineageBed();
        _bed.Book.SetCards([LineageBed.Card(LineageBed.ParentKey, "Parent card", LineageBed.ParentSession)]);
        _observer = _bed.Observer();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task OnLines_RecordsACheckpointForACompactionAndSavesItsSummaryBesideTheCard()
    {
        List<string> changed = [];
        _observer.CheckpointChanged += changed.Add;

        _observer.OnLines(Source,
        [
            Lines.Prompt(10),
            Lines.Assistant(20, new JsonObject { ["input_tokens"] = 100, ["output_tokens"] = 20 }),
            Lines.Prompt(30),
            Lines.Boundary(40, BoundaryUuid),
            Lines.Summary(50, "Summary of the design so far."),
        ]);

        Checkpoint checkpoint = (await _bed.Store.ReadAsync(LineageBed.ParentKey, CancellationToken.None)).Checkpoints.Single();

        Assert.Multiple(() =>
        {
            Assert.That(checkpoint.Kind, Is.EqualTo(CheckpointKind.Compaction));
            Assert.That(checkpoint.Name, Is.EqualTo("Compaction (manual) 2030-01-02 08:00 UTC"));
            Assert.That((checkpoint.SessionId, checkpoint.LineUuid, checkpoint.ByteOffset), Is.EqualTo((LineageBed.ParentSession, BoundaryUuid, (long?)40)));
            Assert.That((checkpoint.Trigger, checkpoint.PreTokens, checkpoint.PostTokens), Is.EqualTo(("manual", (long?)150_000, (long?)9_000)));
            Assert.That(checkpoint.Turns, Is.EqualTo(2));
            Assert.That(checkpoint.ContextTokens, Is.EqualTo(9_000));
            Assert.That(checkpoint.SummaryPath, Is.EqualTo(_bed.Store.SummaryPathFor(LineageBed.ParentKey, checkpoint.Id)));
            Assert.That(File.ReadAllText(checkpoint.SummaryPath!), Is.EqualTo("Summary of the design so far."));
            Assert.That(checkpoint.SummaryPath, Does.StartWith(Path.Combine(_bed.CardsRoot, LineageBed.ParentKey)));
            Assert.That(changed, Is.EqualTo(new[] { LineageBed.ParentKey }));
        });
    }

    [Test]
    public async Task OnLines_SavesASummaryThatArrivesInALaterBatchAgainstTheSameCheckpoint()
    {
        _observer.OnLines(Source, [Lines.Boundary(40, BoundaryUuid)]);
        _observer.OnLines(Source, [Lines.Summary(50, "Arrived on the next pass.")]);

        Checkpoint checkpoint = (await _bed.Store.ReadAsync(LineageBed.ParentKey, CancellationToken.None)).Checkpoints.Single();

        Assert.That(File.ReadAllText(checkpoint.SummaryPath!), Is.EqualTo("Arrived on the next pass."));
    }

    [Test]
    public async Task OnLines_DeliveredTwiceRecordsOneCheckpointAndCountsEachTurnOnce()
    {
        TranscriptLine[] batch = [Lines.Prompt(10), Lines.Boundary(20, BoundaryUuid), Lines.Summary(30, "Once."), Lines.Prompt(40)];

        _observer.OnLines(Source, batch);
        _observer.OnLines(Source, batch);

        CardLineage lineage = await _bed.Store.ReadAsync(LineageBed.ParentKey, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(lineage.Checkpoints, Has.Count.EqualTo(1));
            Assert.That(lineage.Gauge!.Turns, Is.EqualTo(2));
            Assert.That(lineage.Gauge.LastOffset, Is.EqualTo(40));
        });
    }

    [Test]
    public void OnLines_CountsPromptsAsTurnsAndNotToolResultsMetaLinesOrSummaries()
    {
        _observer.OnLines(Source,
        [
            Lines.Prompt(10), Lines.ToolResult(20), Lines.Meta(30), Lines.Summary(40, "Not a prompt."), Lines.Assistant(50, null), Lines.Prompt(60),
        ]);

        Assert.That(_bed.Book.Gauge(LineageBed.ParentSession)!.Turns, Is.EqualTo(2));
    }

    [Test]
    public void OnLines_ReadsTheContextSizeFromTheLatestAssistantLinesUsage()
    {
        _observer.OnLines(Source,
        [
            Lines.Assistant(10, new JsonObject { ["input_tokens"] = 10, ["output_tokens"] = 5 }),
            Lines.Assistant(20, new JsonObject
            {
                ["input_tokens"] = 1_000, ["cache_creation_input_tokens"] = 2_000, ["cache_read_input_tokens"] = 40_000, ["output_tokens"] = 300,
            }),
        ]);

        Assert.That(_bed.Book.Gauge(LineageBed.ParentSession)!.ContextTokens, Is.EqualTo(43_300));
    }

    [Test]
    public void OnLines_LeavesTheContextSizeUnknownWhenNoLineCarriesUsage()
    {
        _observer.OnLines(Source, [Lines.Prompt(10), Lines.Assistant(20, null)]);

        Assert.That(_bed.Book.Gauge(LineageBed.ParentSession)!.ContextTokens, Is.Null);
    }

    [Test]
    public async Task OnLines_KeepsTheGaugeInTheCardsFileSoARestartCarriesOnFromIt()
    {
        _observer.OnLines(Source, [Lines.Prompt(10), Lines.Prompt(20)]);

        LineageBook afterRestart = new();
        afterRestart.SetCards(_bed.Book.Cards);
        afterRestart.PutAll(await _bed.Store.ReadAllAsync(CancellationToken.None));
        new LineageObserver(_bed.Store, afterRestart, _ => null).OnLines(Source, [Lines.Prompt(20), Lines.Prompt(30)]);

        Assert.That(afterRestart.Gauge(LineageBed.ParentSession)!.Turns, Is.EqualTo(3));
    }

    [Test]
    public async Task OnLines_OfAForkDoesNotRecordTheCompactionsItInheritedFromItsParent()
    {
        DateTimeOffset forked = Lines.Start.AddMinutes(10);
        TranscriptSource fork = new("bbbbbbbb-1111-4222-8333-444455556666", null, @"C:\claude\projects\sample\fork.jsonl");

        _bed.Book.SetCards([LineageBed.Card("fork-card", "Fork card", fork.SessionId)]);
        await _bed.ForkAsync(LineageBed.ParentKey, "Parent card", "fork-card", "Fork card", forked);

        _observer.OnLines(fork,
        [
            Lines.Prompt(10),
            Lines.Boundary(20, BoundaryUuid, at: forked.AddMinutes(-5)),
            Lines.Summary(30, "The parent's summary.", at: forked.AddMinutes(-5)),
            Lines.Boundary(40, "1e1e1e1e-1111-4222-8333-444455556666", at: forked.AddMinutes(5)),
            Lines.Summary(50, "The fork's own summary.", at: forked.AddMinutes(5)),
        ]);

        Checkpoint own = (await _bed.Store.ReadAsync("fork-card", CancellationToken.None)).Checkpoints.Single();

        Assert.That(File.ReadAllText(own.SummaryPath!), Is.EqualTo("The fork's own summary."));
    }

    [Test]
    public async Task OnLines_OfASessionNoCardFollowsRecordsNothing()
    {
        _observer.OnLines(new TranscriptSource("cccccccc-1111-4222-8333-444455556666", null, @"C:\claude\projects\sample\other.jsonl"),
            [Lines.Boundary(10, BoundaryUuid)]);

        Assert.That(await _bed.Store.ReadAllAsync(CancellationToken.None), Is.Empty);
    }

    [Test]
    public void OnLines_FindsTheCardOfASessionTheBoardHasNotShownYetThroughTheIndex()
    {
        _bed.Book.SetCards([]);

        _bed.Observer(sessionId => sessionId == LineageBed.ParentSession ? LineageBed.ParentKey : null).OnLines(Source, [Lines.Prompt(10)]);

        Assert.That(_bed.Book.Lineage(LineageBed.ParentKey).Gauge!.Turns, Is.EqualTo(1));
    }

    [Test]
    public void OnLines_OfASubAgentIsNotTheCardsConversation()
    {
        _observer.OnLines(Source with { AgentId = "0123456789abcdef0" }, [Lines.Prompt(10), Lines.Boundary(20, BoundaryUuid)]);

        Assert.That(_bed.Book.Gauge(LineageBed.ParentSession), Is.Null);
    }

    [Test]
    public void OnRestarted_CountsTheFileAgainFromItsFirstLine()
    {
        _observer.OnLines(Source, [Lines.Prompt(10), Lines.Prompt(20)]);

        _observer.OnRestarted(Source, default);
        _observer.OnLines(Source, [Lines.Prompt(10)]);

        Assert.That(_bed.Book.Gauge(LineageBed.ParentSession)!.Turns, Is.EqualTo(1));
    }
}
