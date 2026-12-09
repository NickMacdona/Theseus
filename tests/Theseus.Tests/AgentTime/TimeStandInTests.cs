using Theseus.Core.Abstractions;
using Theseus.Core.AgentTime;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Liveness;
using Theseus.Core.Transcripts;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.AgentTime;

/// <summary>
/// A stand-in session runs one sub-agent that writes a file and one that only reads; the real
/// follower pumps its transcripts into the tracker.
/// </summary>
[TestFixture]
[NonParallelizable]
public class TimeStandInTests
{
    private const string SessionId = "4d4d4d4d-1111-4222-8333-444455556666";

    private StandInSession _session = null!;

    [SetUp]
    public void SetUp() => _session = StandInSession.Create();

    [TearDown]
    public void TearDown() => _session.Dispose();

    [Test]
    public async Task Pump_CountsTheSubAgentThatWroteAFileAndNotTheOneThatOnlyReadAndSaysWhy()
    {
        TheseusPaths paths = new(_session.DataDirectory, _session.ClaudeHome);
        TranscriptFollower follower = new(paths, paths.TranscriptOffsetsFile);
        CardDataStore store = new(paths.CardsRoot);
        SystemClock clock = new();
        await using AgentTimeTracker tracker = new(follower, store, AgentTimeRules.Default, clock);
        follower.Subscribe(tracker);
        AgentTimeService service = new(tracker, new CardTimeStore(store), new AttendedTimeReader(paths.AttentionFile),
            new SleepLog(SleepLog.PathIn(paths)), new ListRunLog(), clock, TimeZoneInfo.Utc);
        Workstream card = TimeBed.CardOf("sample-card", SessionId);

        await service.RefreshAsync([card], CancellationToken.None);
        await tracker.WhenIdleAsync();

        _session.WriteScenario("""
            {"toolMs":30,"steps":[
              {"type":"sub-agent","agentType":"general-purpose","description":"Build the widget","writesFiles":true,
               "tools":[{"name":"Glob","input":{"pattern":"**/*.cs"}}]},
              {"type":"sub-agent","agentType":"Explore","description":"Find the widget tests",
               "tools":[{"name":"Read","input":{"file_path":"C:\\work\\sample\\widget.cs"}},{"name":"Grep","input":{"pattern":"Widget"}}]},
              {"type":"exit"}
            ]}
            """);
        _session.SendPrompt(SessionId, "Now find the tests.");

        int exitCode = await _session.RunAsync("--session-id", SessionId, "Build the widget.");
        Assert.That(exitCode, Is.Zero, _session.Diagnostics());

        follower.Follow(SessionId);
        TranscriptPass pass = await follower.PumpAsync(CancellationToken.None);
        CardTimeFigures figures = (await service.RefreshAsync([card], CancellationToken.None)).Single();

        SourceFigure session = figures.Sources.Single(source => !source.Source.IsSubAgent);
        SourceFigure builder = figures.Sources.Single(source => source.Source.Description == "Build the widget");
        SourceFigure reader = figures.Sources.Single(source => source.Source.Description == "Find the widget tests");

        Assert.Multiple(() =>
        {
            Assert.That(pass.LinesDelivered, Is.GreaterThan(0), "the lines came through the pump, not a replay");
            Assert.That(figures.Sources, Has.Count.EqualTo(3));
            Assert.That((builder.Source.Counted, builder.Source.AgentType, builder.Source.Running), Is.EqualTo((true, "general-purpose", false)));
            Assert.That(builder.Source.Why, Does.StartWith("wrote a file: Write ").And.Contain("standin-"));
            Assert.That((reader.Source.Counted, reader.Source.Why), Is.EqualTo((false, AgentTimeRules.NotCountedReason)));
            Assert.That(session.Seconds, Is.GreaterThan(0));
            Assert.That(builder.Seconds, Is.GreaterThan(0));
            Assert.That(reader.Seconds, Is.GreaterThan(0));
            Assert.That(figures.AgentTotalSeconds, Is.EqualTo(session.Seconds + builder.Seconds).Within(0.0005),
                "the session and the sub-agent that wrote, not the one that only read");
            Assert.That(figures.Measuring, Is.False);
        });
    }
}
