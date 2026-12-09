using Theseus.Core.Liveness;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Liveness;

[TestFixture]
public class ActivityTrackerTests
{
    private static readonly DateTimeOffset T0 = Lines.T0;

    private ManualClock _clock = null!;
    private ActivityTracker _tracker = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new ManualClock(T0);
        _tracker = new ActivityTracker(() => _clock.UtcNow, Lines.Settings);
    }

    [Test]
    public void OnLines_KeepsTheLastLineTimeAndTheOpenToolCall()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0.AddMinutes(1)), Lines.ToolUse(T0.AddMinutes(2), "toolu_1", "Bash")]);

        ActivityFacts facts = Facts();

        Assert.That(facts.LastLineUtc, Is.EqualTo(T0.AddMinutes(2)));
        Assert.That(facts.LastTool, Is.EqualTo(new ToolActivity("Bash", T0.AddMinutes(2))));
        Assert.That(facts.OpenTool, Is.EqualTo(new ToolActivity("Bash", T0.AddMinutes(2))));
    }

    [Test]
    public void OnLines_ClosesAToolCallOnItsResult()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash"), Lines.ToolResult(T0.AddMinutes(4), "toolu_1")]);

        ActivityFacts facts = Facts();

        Assert.That(facts.OpenTool, Is.Null);
        Assert.That(facts.LastTool, Is.EqualTo(new ToolActivity("Bash", T0)));
        Assert.That(facts.LastLineUtc, Is.EqualTo(T0.AddMinutes(4)));
    }

    [Test]
    public void OnLines_ShowsTheLongestRunningOfSeveralOpenCalls()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash"), Lines.ToolUse(T0.AddMinutes(1), "toolu_2", "Read")]);

        Assert.That(Facts().OpenTool, Is.EqualTo(new ToolActivity("Bash", T0)));
        Assert.That(Facts().LastTool, Is.EqualTo(new ToolActivity("Read", T0.AddMinutes(1))));
    }

    [Test]
    public void OnLines_AnEndOfTurnClosesCallsThatNeverGotAResult()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash"), Lines.TurnEnd(T0.AddMinutes(1))]);

        Assert.That(Facts().OpenTool, Is.Null);
    }

    [Test]
    public void OnLines_DeliveredAgainChangeNothing()
    {
        TranscriptLine[] batch =
        [
            Lines.Text(T0, "u1"), Lines.ToolUse(T0.AddMinutes(1), "toolu_1", "Bash", "u2"), Lines.ToolResult(T0.AddMinutes(2), "toolu_1", "u3"),
            Lines.ToolUse(T0.AddMinutes(3), "toolu_2", "Grep", "u4"),
        ];

        _tracker.OnLines(Lines.Main, batch);
        ActivityFacts once = Facts();
        _clock.Advance(TimeSpan.FromMinutes(5));
        _tracker.OnLines(Lines.Main, batch);
        _tracker.OnLines(Lines.Main, batch[..3]);

        Assert.That(Facts(), Is.EqualTo(once));
    }

    [Test]
    public void OnLines_AReplayedOldCallDoesNotReopenOrMoveTimeBack()
    {
        TranscriptLine use = Lines.ToolUse(T0, "toolu_1", "Bash");
        _tracker.OnLines(Lines.Main, [use, Lines.ToolResult(T0.AddMinutes(1), "toolu_1"), Lines.Text(T0.AddMinutes(9))]);

        _tracker.OnLines(Lines.Main, [use]);

        Assert.That(Facts().OpenTool, Is.Null);
        Assert.That(Facts().LastLineUtc, Is.EqualTo(T0.AddMinutes(9)));
    }

    [Test]
    public void OnLines_ALineWithoutATimestampCountsAsWhenItWasRead()
    {
        _clock.UtcNow = T0.AddMinutes(7);
        _tracker.OnLines(Lines.Main, [TranscriptLine.TryParse("""{"type":"progress","uuid":"p1"}""")!]);

        Assert.That(Facts().LastLineUtc, Is.EqualTo(T0.AddMinutes(7)));
    }

    [Test]
    public void SubAgent_KeepsItsTypeDescriptionLastLineAndToolFromItsOwnTranscriptAndMeta()
    {
        _tracker.OnLines(Lines.Agent(), [Lines.ToolUse(T0.AddMinutes(1), "toolu_a", "Glob")]);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));

        SubAgentActivity agent = Snapshot().SubAgents.Single();

        Assert.That((agent.AgentId, agent.AgentType, agent.Description, agent.Finished), Is.EqualTo((Lines.AgentId, "Explore", "Find things", false)));
        Assert.That(agent.Facts.LastLineUtc, Is.EqualTo(T0.AddMinutes(1)));
        Assert.That(agent.Facts.OpenTool, Is.EqualTo(new ToolActivity("Glob", T0.AddMinutes(1))));
        Assert.That(Snapshot().Facts.LastLineUtc, Is.Null, "the sub-agent's lines are its own");
        Assert.That(Snapshot().ReferenceUtc, Is.EqualTo(T0.AddMinutes(1)), "but they count as the session's activity");
    }

    [Test]
    public void SubAgent_FinishedIsSetFromTheMetaAndDroppedAfterTheRetention()
    {
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(5);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: true));

        _clock.UtcNow = T0.AddMinutes(5) + Lines.Settings.SubAgentRetention;
        SubAgentActivity kept = Snapshot().SubAgents.Single();
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.That((kept.Finished, kept.FinishedUtc), Is.EqualTo((true, (DateTimeOffset?)T0.AddMinutes(5))));
        Assert.That(Snapshot().SubAgents, Is.Empty);
    }

    [Test]
    public void SubAgent_ThatNeverFinishesIsDroppedOnceGoneForLongerThanTheRetention()
    {
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0)]);

        _clock.UtcNow = T0 + Lines.Settings.GoneAfter + Lines.Settings.SubAgentRetention;
        int kept = Snapshot().SubAgents.Count;
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.That((kept, Snapshot().SubAgents.Count), Is.EqualTo((1, 0)));
    }

    [Test]
    public void Retain_ForgetsSessionsNoCardFollowsAnyMore()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);

        _tracker.Retain(new HashSet<string> { "another-session" });

        Assert.That(_tracker.Snapshot(Lines.SessionId, Lines.Settings.GoneAfter), Is.Null);
    }

    [Test]
    public void Watch_StartsTheReferenceWhenTheBoardFirstSeesASessionThatHasWrittenNothing()
    {
        _clock.UtcNow = T0.AddMinutes(3);
        _tracker.Watch(Lines.SessionId);
        _clock.Advance(TimeSpan.FromMinutes(5));
        _tracker.Watch(Lines.SessionId);

        Assert.That(Snapshot().ReferenceUtc, Is.EqualTo(T0.AddMinutes(3)));
    }

    private SessionActivitySnapshot Snapshot() => _tracker.Snapshot(Lines.SessionId, Lines.Settings.GoneAfter)!;

    private ActivityFacts Facts() => Snapshot().Facts;
}
