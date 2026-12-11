using Theseus.Core.Cards;
using Theseus.Core.Liveness;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Liveness;

/// <summary>The quiet and gone rules, the sleep they leave out, and telling the owner once per spell.</summary>
[TestFixture]
public class LivenessBoardTests
{
    private const string Card = "sample-card";

    private static readonly DateTimeOffset T0 = Lines.T0;

    private string _folder = null!;
    private ManualClock _clock = null!;
    private SleepLog _sleep = null!;
    private CardLog _log = null!;
    private ActivityTracker _tracker = null!;
    private LivenessBoard _board = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Lines.TempFolder("board");
        _clock = new ManualClock(T0);
        _sleep = new SleepLog(Path.Combine(_folder, SleepLog.FileName));
        _log = new CardLog(Path.Combine(_folder, "cards"));
        Restart();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public async Task Quiet_BetweenToolCallsAfterMoreThanTheThresholdOfSilence()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Read"), Lines.ToolResult(T0, "toolu_1")]);

        _clock.UtcNow = T0 + Lines.Settings.QuietBetweenToolCalls;
        LivenessReport atThreshold = await EvaluateAsync();
        _clock.Advance(TimeSpan.FromSeconds(1));
        LivenessReport after = await EvaluateAsync();

        Assert.That(atThreshold.Cards.Single().IsQuiet, Is.False);
        Assert.That(after.Cards.Single().IsQuiet, Is.True);
        Assert.That(after.Notices, Is.EqualTo(new[] { "Sample card: quiet for 10m while working; its last tool call was Read." }));
    }

    [Test]
    public async Task Quiet_DuringAnOpenToolCallOnlyAfterTheLongerThreshold()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash")]);

        _clock.UtcNow = T0 + Lines.Settings.QuietBetweenToolCalls + TimeSpan.FromMinutes(5);
        LivenessReport longRun = await EvaluateAsync();
        _clock.UtcNow = T0 + Lines.Settings.QuietDuringToolCall + TimeSpan.FromSeconds(1);
        LivenessReport stuck = await EvaluateAsync();

        Assert.That(longRun.Cards.Single().IsQuiet, Is.False, "a long build is normal");
        Assert.That(stuck.Cards.Single().IsQuiet, Is.True);
        Assert.That(stuck.Notices.Single(), Is.EqualTo("Sample card: quiet for 30m while working; Bash has been running for 30m."));
    }

    [Test]
    public async Task Quiet_NeverForASessionTheRegistryDoesNotCallBusy()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddHours(5);

        LivenessReport report = await EvaluateAsync(busy: false);

        Assert.That(report.Cards.Single().IsQuiet, Is.False);
        Assert.That(report.Notices, Is.Empty);
    }

    [Test]
    public async Task Quiet_NotRaisedWhenTheSilenceWasTheMachineAsleep()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        await _sleep.RecordAsync(new SleepInterval(T0.AddMinutes(2), T0.AddHours(3).AddMinutes(40), "power"), CancellationToken.None);
        _clock.UtcNow = T0.AddHours(3).AddMinutes(45);

        LivenessReport report = await EvaluateAsync();

        Assert.That(report.Cards.Single().IsQuiet, Is.False);
        Assert.That(report.Cards.Single().SinceActivity, Is.EqualTo(TimeSpan.FromMinutes(7)));
        Assert.That(report.Notices, Is.Empty);
    }

    [Test]
    public async Task Quiet_IsToldOnceWithOneCardLogEntryAndClearsSilentlyOnTheNextLine()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(11);
        LivenessReport first = await EvaluateAsync();
        _clock.UtcNow = T0.AddMinutes(20);
        LivenessReport again = await EvaluateAsync();

        _tracker.OnLines(Lines.Main, [Lines.Text(T0.AddMinutes(21))]);
        _clock.UtcNow = T0.AddMinutes(22);
        LivenessReport cleared = await EvaluateAsync();

        Assert.Multiple(async () =>
        {
            Assert.That(first.Notices, Has.Count.EqualTo(1));
            Assert.That(again.Cards.Single().IsQuiet, Is.True);
            Assert.That(again.Notices, Is.Empty, "the same spell is not told twice");
            Assert.That(cleared.Cards.Single().IsQuiet, Is.False);
            Assert.That(cleared.Notices, Is.Empty);
            Assert.That(await LogAsync(), Is.EqualTo(new[]
            {
                ("liveness", "Sample card: quiet for 11m while working; it has made no tool call yet.", (string?)Lines.SessionId),
            }));
        });
    }

    [Test]
    public async Task Quiet_ANewSpellAfterActivityIsToldAgain()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(11);
        await EvaluateAsync();
        _tracker.OnLines(Lines.Main, [Lines.Text(T0.AddMinutes(12))]);
        _clock.UtcNow = T0.AddMinutes(23);

        LivenessReport second = await EvaluateAsync();

        Assert.That(second.Notices, Has.Count.EqualTo(1));
        Assert.That(await LogAsync(), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Quiet_IsNotToldAgainAfterTheBoardRestartsForASessionAlreadyQuiet()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash"), Lines.ToolResult(T0, "toolu_1")]);
        _clock.UtcNow = T0.AddMinutes(11);
        await EvaluateAsync();

        Restart();
        _clock.UtcNow = T0.AddMinutes(40);
        LivenessReport afterRestart = await EvaluateAsync();

        Assert.Multiple(async () =>
        {
            Assert.That(afterRestart.Cards.Single().IsQuiet, Is.True, "the spell is restored, not forgotten");
            Assert.That(afterRestart.Cards.Single().SinceActivity, Is.EqualTo(TimeSpan.FromMinutes(40)));
            Assert.That(afterRestart.Cards.Single().LastTool?.Name, Is.EqualTo("Bash"));
            Assert.That(afterRestart.Notices, Is.Empty);
            Assert.That(await LogAsync(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Quiet_AfterARestartASessionThatWroteSinceIsJudgedOnWhatItWrote()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(11);
        await EvaluateAsync();

        Restart();
        _tracker.OnLines(Lines.Main, [Lines.Text(T0.AddMinutes(30))]);
        _clock.UtcNow = T0.AddMinutes(32);
        LivenessReport report = await EvaluateAsync();

        Assert.That(report.Cards.Single().IsQuiet, Is.False);
    }

    [Test]
    public async Task Quiet_ASessionTheBoardHasSeenNoLineFromIsTimedFromWhenTheBoardBeganWatching()
    {
        _clock.UtcNow = T0.AddMinutes(30);
        await EvaluateAsync();
        _clock.UtcNow = T0.AddMinutes(35);

        LivenessReport report = await EvaluateAsync();

        Assert.That(report.Cards.Single().IsQuiet, Is.False);
        Assert.That(report.Cards.Single().SinceActivity, Is.EqualTo(TimeSpan.FromMinutes(5)));
    }

    [Test]
    public async Task Quiet_NotRaisedForASessionWhoseSubAgentIsStillWriting()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_task", "Task")]);
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0.AddMinutes(40))]);
        _clock.UtcNow = T0.AddMinutes(45);

        LivenessReport report = await EvaluateAsync();

        Assert.That(report.Cards.Single().IsQuiet, Is.False);
        Assert.That(report.Cards.Single().OpenTool?.Name, Is.EqualTo("Task"));
        Assert.That(report.Cards.Single().Running, Is.EqualTo(1));
    }

    [Test]
    public async Task Session_WithARunningSubAgentIsNeitherQuietNorProbablyDeadPastEitherThreshold()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_task", "Task")]);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0.AddMinutes(33))]);
        _clock.UtcNow = T0.AddMinutes(35);
        LivenessReport pastQuiet = await EvaluateAsync();
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0.AddMinutes(65))]);
        _clock.UtcNow = T0.AddMinutes(70);
        LivenessReport pastGone = await EvaluateAsync();

        Assert.Multiple(() =>
        {
            foreach (LivenessReport report in new[] { pastQuiet, pastGone })
            {
                CardLiveness card = report.Cards.Single();
                Assert.That((card.IsQuiet, card.IsProbablyDead, card.WaitingOnSubAgents, card.SinceActivity),
                    Is.EqualTo((false, false, true, TimeSpan.FromMinutes(report == pastQuiet ? 2 : 5))));
                Assert.That(report.Notices, Is.Empty);
            }
        });
    }

    [Test]
    public async Task Session_BecomesQuietWithOneNoticeOnceItsSubAgentGoesSilentPastTheThreshold()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_task", "Task")]);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0.AddMinutes(40))]);
        _clock.UtcNow = T0.AddMinutes(71);
        LivenessReport quiet = await EvaluateAsync();
        _clock.UtcNow = T0.AddMinutes(101);
        LivenessReport dead = await EvaluateAsync();

        Assert.Multiple(() =>
        {
            Assert.That((quiet.Cards.Single().IsQuiet, quiet.Cards.Single().IsProbablyDead, quiet.Cards.Single().WaitingOnSubAgents),
                Is.EqualTo((true, false, false)));
            Assert.That(quiet.Notices.Where(notice => !notice.Contains("sub-agent", StringComparison.Ordinal)), Is.EqualTo(new[]
            {
                "Sample card: quiet for 31m while working; Task has been running for 1h 11m.",
            }));
            Assert.That((dead.Cards.Single().IsProbablyDead, dead.Cards.Single().SubAgents.Single().State),
                Is.EqualTo((true, SubAgentState.ProbablyDead)));
            Assert.That(dead.Notices, Is.Empty, "the session's spell and the sub-agent's are each told once");
        });
    }

    [Test]
    public async Task Session_IsNotKeptAliveByASubAgentThatHasFinished()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_task", "Task")]);
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0.AddMinutes(40))]);
        _clock.UtcNow = T0.AddMinutes(40);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: true));
        _clock.UtcNow = T0.AddMinutes(45);

        LivenessReport report = await EvaluateAsync();

        Assert.That((report.Cards.Single().IsQuiet, report.Cards.Single().WaitingOnSubAgents, report.Cards.Single().SinceActivity),
            Is.EqualTo((true, false, TimeSpan.FromMinutes(45))));
    }

    [Test]
    public async Task Session_IsNotKeptAliveByASubAgentThatIsProbablyDead()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_task", "Task")]);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0.AddMinutes(5))]);
        _clock.UtcNow = T0.AddMinutes(66);

        LivenessReport report = await EvaluateAsync();

        Assert.That((report.Cards.Single().IsProbablyDead, report.Cards.Single().WaitingOnSubAgents, report.Cards.Single().SubAgents.Single().State),
            Is.EqualTo((true, false, SubAgentState.ProbablyDead)));
    }

    [Test]
    public async Task Session_IsNotKeptAliveByAnotherCardsSubAgent()
    {
        const string otherSession = "99999999-2222-4333-8444-555555555555";
        TranscriptSource otherAgent = new(otherSession, Lines.AgentId, $@"<root>\projects\sample\{otherSession}\subagents\agent-{Lines.AgentId}.jsonl");
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_task", "Task")]);
        _tracker.OnSubAgentMeta(otherAgent, Lines.Meta(finished: false));
        _tracker.OnLines(otherAgent, [Lines.Text(T0.AddMinutes(65))]);
        _clock.UtcNow = T0.AddMinutes(70);

        LivenessReport report = await _board.EvaluateAsync(
            [new LivenessCard(Card, "Sample card", Lines.SessionId, true), new LivenessCard("other-card", "Other card", otherSession, true)],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Lines.SessionId, otherSession },
            CancellationToken.None);

        Assert.That(report.Cards.Select(card => (card.CardKey, card.IsProbablyDead, card.WaitingOnSubAgents)), Is.EqualTo(new[]
        {
            (Card, true, false), ("other-card", false, true),
        }));
    }

    [Test]
    public async Task SubAgent_UnfinishedAndSilentIsQuietCountedAsRunningAndToldOnce()
    {
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.ToolUse(T0, "toolu_a", "Glob"), Lines.ToolResult(T0, "toolu_a")]);
        _clock.UtcNow = T0.AddMinutes(11);

        LivenessReport report = await EvaluateAsync(busy: false);
        LivenessReport again = await EvaluateAsync(busy: false);

        CardLiveness card = report.Cards.Single();
        Assert.That(card.SubAgents.Single().State, Is.EqualTo(SubAgentState.Quiet));
        Assert.That((card.Running, card.QuietSubAgents, card.NeedsAttention), Is.EqualTo((1, 1, true)));
        Assert.That(report.Notices, Is.EqualTo(new[] { "Sample card: sub-agent Explore \"Find things\" quiet for 11m; its last tool call was Glob." }));
        Assert.That(again.Notices, Is.Empty);
        Assert.That((await LogAsync()).Single().Reference, Is.EqualTo(Lines.AgentId));
    }

    [Test]
    public async Task SubAgent_SilentMuchLongerIsProbablyDeadAndNoLongerCountedAsRunning()
    {
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.ToolUse(T0, "toolu_a", "Bash")]);
        _clock.UtcNow = T0 + Lines.Settings.GoneAfter + TimeSpan.FromMinutes(1);

        LivenessReport report = await EvaluateAsync(busy: false);

        CardLiveness card = report.Cards.Single();
        Assert.That(card.SubAgents.Single().State, Is.EqualTo(SubAgentState.ProbablyDead));
        Assert.That((card.Running, card.DeadSubAgents), Is.EqualTo((0, 1)));
        Assert.That(report.Notices.Single(), Does.Contain("has written nothing for 1h 1m and is probably dead"));
    }

    [Test]
    public void Default_GoneAfterIsOneHour()
    {
        Assert.That(new LivenessSettings().GoneAfter, Is.EqualTo(TimeSpan.FromHours(1)));
    }

    [Test]
    public async Task Session_BusyAndSilentPastGoneAfterIsProbablyDead()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash")]);
        _clock.UtcNow = T0 + Lines.Settings.GoneAfter + TimeSpan.FromMinutes(1);

        LivenessReport past = await EvaluateAsync();

        Assert.Multiple(() =>
        {
            Assert.That((past.Cards.Single().IsQuiet, past.Cards.Single().IsProbablyDead, past.Cards.Single().NeedsAttention),
                Is.EqualTo((true, true, true)));
            Assert.That(past.Notices, Is.EqualTo(new[]
            {
                "Sample card: has written nothing for 1h 1m while working and is probably dead; Bash has been running for 1h 1m.",
            }));
        });
    }

    [Test]
    public async Task Session_NotProbablyDeadAtExactlyGoneAfter()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash")]);
        _clock.UtcNow = T0 + Lines.Settings.GoneAfter;

        LivenessReport report = await EvaluateAsync();

        Assert.That((report.Cards.Single().IsQuiet, report.Cards.Single().IsProbablyDead), Is.EqualTo((true, false)));
    }

    [Test]
    public async Task Session_NeverProbablyDeadWhenTheRegistryDoesNotCallItBusy()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddHours(5);

        LivenessReport report = await EvaluateAsync(busy: false);

        Assert.That(report.Cards.Single().IsProbablyDead, Is.False);
    }

    [Test]
    public async Task Session_NotProbablyDeadWhenSleepBringsTheSilenceUnderGoneAfter()
    {
        _tracker.OnLines(Lines.Main, [Lines.ToolUse(T0, "toolu_1", "Bash")]);
        await _sleep.RecordAsync(new SleepInterval(T0.AddMinutes(5), T0.AddHours(3), "power"), CancellationToken.None);
        _clock.UtcNow = T0.AddHours(3).AddMinutes(40);

        LivenessReport report = await EvaluateAsync();

        Assert.That((report.Cards.Single().IsQuiet, report.Cards.Single().IsProbablyDead), Is.EqualTo((true, false)));
    }

    [Test]
    public async Task Session_AQuietSpellThatBecomesProbablyDeadIsNotToldAgain()
    {
        _tracker.OnLines(Lines.Main, [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(11);
        LivenessReport quiet = await EvaluateAsync();
        _clock.UtcNow = T0.AddMinutes(90);
        LivenessReport dead = await EvaluateAsync();

        Assert.Multiple(async () =>
        {
            Assert.That(quiet.Notices, Has.Count.EqualTo(1));
            Assert.That(dead.Cards.Single().IsProbablyDead, Is.True);
            Assert.That(dead.Notices, Is.Empty, "one spell, one notice");
            Assert.That(await LogAsync(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SubAgent_AQuietSpellThatBecomesProbablyDeadIsNotToldAgain()
    {
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(11);
        LivenessReport quiet = await EvaluateAsync(busy: false);
        _clock.UtcNow = T0.AddMinutes(90);
        LivenessReport dead = await EvaluateAsync(busy: false);

        Assert.Multiple(async () =>
        {
            Assert.That(quiet.Notices, Has.Count.EqualTo(1));
            Assert.That(dead.Cards.Single().SubAgents.Single().State, Is.EqualTo(SubAgentState.ProbablyDead));
            Assert.That(dead.Notices, Is.Empty, "one spell, one notice");
            Assert.That(await LogAsync(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SubAgent_FinishedIsNeverQuietAndIsListedForTheRetentionPeriod()
    {
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0)]);
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: true));
        _clock.UtcNow = T0.AddMinutes(59);

        LivenessReport listed = await EvaluateAsync(busy: false);
        _clock.UtcNow = T0.AddMinutes(61);
        LivenessReport dropped = await EvaluateAsync(busy: false);

        Assert.That(listed.Cards.Single().SubAgents.Single().State, Is.EqualTo(SubAgentState.Finished));
        Assert.That(listed.Notices, Is.Empty);
        Assert.That(dropped.Cards.Single().SubAgents, Is.Empty);
    }

    [Test]
    public async Task SubAgent_QuietSpellIsNotToldAgainAfterARestart()
    {
        _tracker.OnSubAgentMeta(Lines.Agent(), Lines.Meta(finished: false));
        _tracker.OnLines(Lines.Agent(), [Lines.Text(T0)]);
        _clock.UtcNow = T0.AddMinutes(11);
        await EvaluateAsync();

        Restart();
        _clock.UtcNow = T0.AddMinutes(30);
        LivenessReport report = await EvaluateAsync();

        Assert.That(report.Cards.Single().SubAgents.Single().State, Is.EqualTo(SubAgentState.Quiet));
        Assert.That(report.Cards.Single().SubAgents.Single().Label, Is.EqualTo("Explore \"Find things\""));
        Assert.That(report.Notices, Is.Empty);
    }

    private void Restart()
    {
        _tracker = new ActivityTracker(() => _clock.UtcNow, Lines.Settings);
        _board = new LivenessBoard(_tracker, _sleep, new CardDataStore(Path.Combine(_folder, "cards")), _log, _clock, Lines.Settings);
    }

    private Task<LivenessReport> EvaluateAsync(bool busy = true) => _board.EvaluateAsync(
        [new LivenessCard(Card, "Sample card", Lines.SessionId, busy)],
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Lines.SessionId },
        CancellationToken.None);

    private async Task<List<(string Kind, string Text, string? Reference)>> LogAsync()
    {
        List<(string Kind, string Text, string? Reference)> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(Card, CancellationToken.None))
        {
            entries.Add((entry.Kind, entry.Text, entry.Reference));
        }

        return entries;
    }
}
