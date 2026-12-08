using System.Text;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Transcripts;

[TestFixture]
public class TranscriptFollowerTests
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private string _root = string.Empty;
    private string _projects = string.Empty;
    private string _project = string.Empty;
    private string _offsetsFile = string.Empty;
    private CountingFileOpener _opener = null!;
    private RecordingObserver _observer = null!;
    private TranscriptFollower _follower = null!;

    private string MainPath => Path.Combine(_project, TranscriptFixtures.SessionId + ".jsonl");

    private string SubAgentsFolder => Path.Combine(_project, TranscriptFixtures.SessionId, "subagents");

    private string SubAgentPath => Path.Combine(SubAgentsFolder, $"agent-{TranscriptFixtures.AgentId}.jsonl");

    private string SubAgentMetaPath => Path.Combine(SubAgentsFolder, $"agent-{TranscriptFixtures.AgentId}.meta.json");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-transcripts-{Guid.NewGuid():N}");
        _projects = Path.Combine(_root, "projects");
        _project = Path.Combine(_projects, TranscriptFixtures.ProjectFolder);
        Directory.CreateDirectory(_project);
        Directory.CreateDirectory(Path.Combine(_projects, "C--another-project"));
        _offsetsFile = Path.Combine(_root, "data", "transcript-offsets.json");
        _opener = new CountingFileOpener();
        _observer = new RecordingObserver();
        _follower = NewFollower(_observer);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public async Task PumpAsync_DeliversEveryCompleteLineOnTheFirstPass()
    {
        Write(MainPath, TranscriptFixtures.FullTranscript());

        TranscriptPass pass = await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Lines.Select(line => line.Type), Is.EqualTo(new[]
        {
            "permission-mode", "user", "assistant", "user", "system", "system", "user", "some-future-record",
        }));
        Assert.That(pass.LinesDelivered, Is.EqualTo(8));
        Assert.That(_observer.Batches.Single().Source, Is.EqualTo(new TranscriptSource(TranscriptFixtures.SessionId, null, MainPath)));
    }

    [Test]
    public async Task PumpAsync_ReportsAMalformedLineWithItsByteOffsetAndSkipsIt()
    {
        string before = TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt);
        Write(MainPath, before + TranscriptFixtures.Lines(TranscriptFixtures.Malformed, TranscriptFixtures.TurnDuration));

        TranscriptPass pass = await _follower.PumpAsync(CancellationToken.None);

        Assert.That(pass.MalformedLines, Is.EqualTo(1));
        Assert.That(_observer.MalformedLines.Single().Offset, Is.EqualTo(Utf8.GetByteCount(before)));
        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001", "s-0001" }));
    }

    [Test]
    public async Task PumpAsync_MakesNoObserverCallAndReadsNothingWhenNothingIsNew()
    {
        Write(MainPath, TranscriptFixtures.FullTranscript());
        WriteSubAgent();
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();
        _opener.Reset();

        TranscriptPass pass = await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Calls, Is.Zero);
        Assert.That(pass.BytesRead, Is.Zero);
        Assert.That(_opener.BytesRead, Is.Zero);
    }

    [Test]
    public async Task PumpAsync_DeliversOnlyTheLinesAppendedSinceTheLastPass()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt, TranscriptFixtures.AssistantToolCalls));
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        Append(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.ToolResults, TranscriptFixtures.TurnDuration));
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0002", "s-0001" }));
    }

    [Test]
    public async Task PumpAsync_HoldsBackAnIncompleteLastLineUntilItIsComplete()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt) + TranscriptFixtures.IncompleteTail);
        await _follower.PumpAsync(CancellationToken.None);
        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001" }));
        _observer.Clear();

        Append(MainPath, TranscriptFixtures.IncompleteTailCompletion);
        await _follower.PumpAsync(CancellationToken.None);
        Assert.That(_observer.Calls, Is.Zero);

        Append(MainPath, "\n");
        await _follower.PumpAsync(CancellationToken.None);

        TranscriptLine completed = _observer.Lines.Single();
        Assert.That(completed.Uuid, Is.EqualTo("u-0004"));
        Assert.That(completed.Text, Is.EqualTo(TranscriptFixtures.IncompleteTail + TranscriptFixtures.IncompleteTailCompletion));
    }

    [Test]
    public async Task PumpAsync_RestartsAFileThatBecameShorterThanItsOffset()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt, TranscriptFixtures.AssistantToolCalls));
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.TurnDuration));
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Restarts.Single().Reason, Is.EqualTo(TranscriptRestartReason.Truncated));
        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "s-0001" }));
    }

    [Test]
    public async Task PumpAsync_RestartsAFileWhoseReadBytesWereReplaced()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.AssistantToolCalls, TranscriptFixtures.ToolResults));
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Restarts.Single().Reason, Is.EqualTo(TranscriptRestartReason.Replaced));
        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "a-0001", "u-0002" }));
    }

    [Test]
    public async Task PumpAsync_DiscoversASubAgentFileThatAppearsOnALaterPass()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        WriteSubAgent();
        await _follower.PumpAsync(CancellationToken.None);

        (TranscriptSource source, IReadOnlyList<TranscriptLine> lines) = _observer.Batches.Single();
        Assert.That(source, Is.EqualTo(new TranscriptSource(TranscriptFixtures.SessionId, TranscriptFixtures.AgentId, SubAgentPath)));
        Assert.That(lines.Single().Uuid, Is.EqualTo("sa-0001"));
    }

    [Test]
    public async Task PumpAsync_FindsWorkflowAgentsWrittenBelowTheSubAgentsFolder()
    {
        string workflowAgent = Path.Combine(SubAgentsFolder, "workflows", "run-1", "agent-0123456789abcdef0.jsonl");
        Write(workflowAgent, TranscriptFixtures.Lines(TranscriptFixtures.SubAgentLine));

        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Batches.Single().Source.AgentId, Is.EqualTo("0123456789abcdef0"));
    }

    [Test]
    public async Task PumpAsync_DeliversASubAgentsMetaAfterItsLines()
    {
        WriteSubAgent();

        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Metas.Single().Meta, Is.EqualTo(new SubAgentMeta(
            TranscriptFixtures.AgentId, "Explore", "Find the widget tests", "tool-task-1", Finished: false)));
    }

    [Test]
    public async Task PumpAsync_ReportsTheMetaAgainWhenItsFinishedFlagChanges()
    {
        WriteSubAgent();
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        Write(SubAgentMetaPath, TranscriptFixtures.SubAgentMetaFinished);
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Metas.Single().Meta.Finished, Is.True);
        Assert.That(_observer.Batches, Is.Empty);
    }

    [Test]
    public async Task PumpAsync_RetriesAMetaFileThatIsHalfWritten()
    {
        WriteSubAgent();
        Write(SubAgentMetaPath, """{"agentType":"Exp""");
        await _follower.PumpAsync(CancellationToken.None);
        Assert.That(_observer.Metas, Is.Empty);

        Write(SubAgentMetaPath, TranscriptFixtures.SubAgentMetaRunning);
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Metas.Single().Meta.AgentType, Is.EqualTo("Explore"));
    }

    [Test]
    public async Task PumpAsync_ContinuesFromTheSavedOffsetsInANewFollower()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        WriteSubAgent();
        await _follower.PumpAsync(CancellationToken.None);
        Append(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.TurnDuration));

        RecordingObserver fresh = new();
        await NewFollower(fresh).PumpAsync(CancellationToken.None);

        Assert.That(fresh.Uuids, Is.EqualTo(new[] { "s-0001" }));
        Assert.That(fresh.Metas, Is.Empty);
    }

    [Test]
    public void PumpAsync_FailsNamingTheOffsetsFileWhenItCannotBeRead()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        Write(_offsetsFile, "{ this is not an offsets file");

        InvalidDataException? exception = Assert.ThrowsAsync<InvalidDataException>(
            () => NewFollower(new RecordingObserver()).PumpAsync(CancellationToken.None));

        Assert.That(exception!.Message, Does.Contain(_offsetsFile));
        Assert.That(File.ReadAllText(_offsetsFile), Is.EqualTo("{ this is not an offsets file"));
    }

    [Test]
    public void PumpAsync_FailsOnAnOffsetsFileOfAnotherVersion()
    {
        Write(_offsetsFile, """{"version":99,"files":{},"metas":{}}""");

        Assert.ThrowsAsync<InvalidDataException>(() => NewFollower(new RecordingObserver()).PumpAsync(CancellationToken.None));
    }

    [Test]
    public async Task ReplayAsync_StreamsTheWholeSessionToOneObserverWithoutMovingTheOffsets()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt, TranscriptFixtures.AssistantToolCalls));
        WriteSubAgent();
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        RecordingObserver late = new();
        await _follower.ReplayAsync(TranscriptFixtures.SessionId, late, null, CancellationToken.None);
        Append(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.TurnDuration));
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(late.Uuids, Is.EqualTo(new[] { "u-0001", "a-0001", "sa-0001" }));
        Assert.That(late.Metas, Has.Count.EqualTo(1));
        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "s-0001" }));
    }

    [Test]
    public async Task ReplayAsync_BeforeAnyPassLeavesTheFirstPassToDeliverEverything()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));

        await _follower.ReplayAsync(TranscriptFixtures.SessionId, new RecordingObserver(), null, CancellationToken.None);
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001" }));
        Assert.That(File.Exists(_offsetsFile), Is.True);
    }

    [Test]
    public async Task ReplayAsync_ReportsProgressUpToEveryByteConsumed()
    {
        string main = TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt);
        string sub = TranscriptFixtures.Lines(TranscriptFixtures.SubAgentLine);
        Write(MainPath, main);
        WriteSubAgent();
        List<long> reports = [];

        await _follower.ReplayAsync(TranscriptFixtures.SessionId, new RecordingObserver(), new SynchronousProgress(reports), CancellationToken.None);

        Assert.That(reports, Is.Ordered);
        Assert.That(reports[^1], Is.EqualTo(Utf8.GetByteCount(main) + Utf8.GetByteCount(sub)));
    }

    [Test]
    public async Task ReplayAsync_DeliversNothingForASessionWithNoTranscriptYet()
    {
        RecordingObserver late = new();

        await _follower.ReplayAsync(TranscriptFixtures.OtherSessionId, late, null, CancellationToken.None);

        Assert.That(late.Calls, Is.Zero);
    }

    [Test]
    public async Task PumpAsync_KeepsDeliveringToOtherObserversWhenOneThrowsThenReportsIt()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        WriteSubAgent();
        RecordingObserver after = new();
        _follower.Subscribe(new ThrowingObserver());
        _follower.Subscribe(after);

        TranscriptObserverException? exception = Assert.ThrowsAsync<TranscriptObserverException>(
            () => _follower.PumpAsync(CancellationToken.None));

        Assert.That(exception!.Failures, Has.Count.EqualTo(2));
        Assert.That(exception.Pass.LinesDelivered, Is.EqualTo(2));
        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001", "sa-0001" }));
        Assert.That(after.Uuids, Is.EqualTo(new[] { "u-0001", "sa-0001" }));
    }

    [Test]
    public async Task PumpAsync_AdvancesTheOffsetsEvenWhenAnObserverThrew()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        _follower.Subscribe(new ThrowingObserver());
        Assert.ThrowsAsync<TranscriptObserverException>(() => _follower.PumpAsync(CancellationToken.None));
        _observer.Clear();

        TranscriptPass pass = await _follower.PumpAsync(CancellationToken.None);

        Assert.That(pass.LinesDelivered, Is.Zero);
        Assert.That(_observer.Calls, Is.Zero);
    }

    [Test]
    public async Task PumpAsync_ReadsNothingForASessionThatIsNotFollowed()
    {
        Write(Path.Combine(_project, TranscriptFixtures.OtherSessionId + ".jsonl"), TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));

        TranscriptPass pass = await _follower.PumpAsync(CancellationToken.None);

        Assert.That(pass.FilesRead, Is.Zero);
        Assert.That(_observer.Calls, Is.Zero);
    }

    [Test]
    public async Task PumpAsync_StopsDeliveringASessionOnceItIsUnfollowed()
    {
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        await _follower.PumpAsync(CancellationToken.None);
        _observer.Clear();

        _follower.Unfollow(TranscriptFixtures.SessionId);
        Append(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.TurnDuration));
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Calls, Is.Zero);
    }

    [Test]
    public async Task PumpAsync_FindsATranscriptThatAppearsAfterTheSessionWasFollowed()
    {
        await _follower.PumpAsync(CancellationToken.None);

        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt));
        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001" }));
    }

    [Test]
    public async Task PumpAsync_DeliversALineLongerThanTheReadBufferWhole()
    {
        string text = new('x', 3 * 1024 * 1024);
        string longLine = $$$"""{"type":"user","uuid":"u-long","message":{"content":"{{{text}}}"}}""";
        Write(MainPath, TranscriptFixtures.Lines(TranscriptFixtures.UserPrompt, longLine, TranscriptFixtures.TurnDuration));

        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001", "u-long", "s-0001" }));
        Assert.That(_observer.Lines.ElementAt(1).Text, Is.EqualTo(longLine));
    }

    [Test]
    public async Task PumpAsync_SplitsManyLinesIntoOrderedBatches()
    {
        string[] lines = Enumerable.Range(0, 5000)
            .Select(index => $$"""{"type":"user","uuid":"u-{{index}}"}""")
            .ToArray();
        Write(MainPath, TranscriptFixtures.Lines(lines));

        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Batches.Count, Is.GreaterThan(1));
        Assert.That(_observer.Uuids, Is.EqualTo(Enumerable.Range(0, 5000).Select(index => $"u-{index}")));
    }

    [Test]
    public async Task PumpAsync_ReadsLinesEndingInCarriageReturnAndLineFeed()
    {
        Write(MainPath, TranscriptFixtures.UserPrompt + "\r\n" + TranscriptFixtures.TurnDuration + "\r\n");

        await _follower.PumpAsync(CancellationToken.None);

        Assert.That(_observer.Uuids, Is.EqualTo(new[] { "u-0001", "s-0001" }));
        Assert.That(_observer.Lines.First().Text, Is.EqualTo(TranscriptFixtures.UserPrompt));
    }

    [TestCase("..")]
    [TestCase("folder\\session")]
    [TestCase("folder/session")]
    [TestCase(" ")]
    public void Follow_RejectsASessionIdThatIsNotAPlainFileName(string sessionId)
    {
        Assert.Throws<ArgumentException>(() => _follower.Follow(sessionId));
    }

    private TranscriptFollower NewFollower(ITranscriptObserver observer)
    {
        TranscriptFollower follower = new(_projects, _offsetsFile, _opener.Open);
        follower.Subscribe(observer);
        follower.Follow(TranscriptFixtures.SessionId);

        return follower;
    }

    private void WriteSubAgent()
    {
        Write(SubAgentPath, TranscriptFixtures.Lines(TranscriptFixtures.SubAgentLine));
        Write(SubAgentMetaPath, TranscriptFixtures.SubAgentMetaRunning);
    }

    private static void Write(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents, Utf8);
    }

    private static void Append(string path, string contents) => File.AppendAllText(path, contents, Utf8);

    private sealed class SynchronousProgress(List<long> reports) : IProgress<long>
    {
        public void Report(long value) => reports.Add(value);
    }
}
