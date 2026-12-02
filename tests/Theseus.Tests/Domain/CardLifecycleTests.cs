using Theseus.Model.Domain;

namespace Theseus.Tests.Domain;

[TestFixture]
public class CardLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 18, 0, 0, TimeSpan.Zero);

    [Test]
    public void For_ShowsAWorkstreamWithALiveSessionAsRunning()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: true, [], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.Running));
    }

    [Test]
    public void For_KeepsSayingAWorkstreamRanAfterItsSessionExits()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, [Run("tailhawk", Now.AddHours(-2))], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.Ended),
            "a session that exited is not a workstream that was never started");
    }

    [Test]
    public void For_ShowsAWorkstreamThatHasNotRunTodayAsNotStarted()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, [Run("tailhawk", Now.AddDays(-1))], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.NotStarted));
    }

    [Test]
    public void For_ShowsAWorkstreamWithNoHistoryAtAllAsNotStarted()
    {
        Assert.That(CardLifecycle.For("tailhawk", "busy", isLive: false, [], Now).Lifecycle,
            Is.EqualTo(SessionLifecycle.NotStarted));
    }

    [Test]
    public void For_IgnoresOtherWorkstreamsRuns()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, [Run("theseus", Now.AddHours(-1))], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.NotStarted));
    }

    [Test]
    public void For_MatchesTheWorkstreamKeyTheWayTheFileSystemDoes()
    {
        var state = CardLifecycle.For("TailHawk", "busy", isLive: false, [Run("tailhawk", Now.AddHours(-1))], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.Ended));
    }

    [Test]
    public void For_DatesTheEndingFromWhenTheSessionActuallyEnded()
    {
        var ended = Now.AddMinutes(-5);
        var run = Run("tailhawk", Now.AddHours(-2)) with { EndedUtc = ended };

        Assert.That(CardLifecycle.For("tailhawk", "busy", isLive: false, [run], Now).Since, Is.EqualTo(ended));
    }

    [Test]
    public void For_SaysNothingAboutWhenARunEndedIfNobodyRecordedIt()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, [Run("tailhawk", Now.AddHours(-2))], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.Ended));
        Assert.That(state.Since, Is.Null,
            "the start is not the ending, and a card that reports one as the other is lying");
    }

    [Test]
    public void For_TakesTheMostRecentOfSeveralRunsToday()
    {
        var ended = Now.AddMinutes(-9);
        IReadOnlyList<SessionRun> runs =
        [
            Run("tailhawk", Now.AddHours(-6)) with { EndedUtc = Now.AddHours(-5) },
            Run("tailhawk", Now.AddMinutes(-10)) with { EndedUtc = ended },
            Run("tailhawk", Now.AddHours(-3)) with { EndedUtc = Now.AddHours(-2) },
        ];

        Assert.That(CardLifecycle.For("tailhawk", "busy", isLive: false, runs, Now).Since, Is.EqualTo(ended));
    }

    [Test]
    public void For_LetsALiveSessionOutrankTheHistory()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: true, [Run("tailhawk", Now.AddHours(-2))], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.Running));
        Assert.That(state.Since, Is.Null);
    }

    private static SessionRun Run(string key, DateTimeOffset started) =>
        new(Guid.NewGuid(), "session-1", key, @"C:\work", null, SessionLaunchMode.FirstRun,
            "Do the thing.", key, "#208DD7", started, null, null, null, null, SessionExitReason.Unknown);

    [Test]
    public void For_ShowsALiveSessionWaitingForAReplyAsNeedingAttention()
    {
        var state = CardLifecycle.For("tailhawk", "waiting", isLive: true, [], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.NeedsAttention));
    }

    [Test]
    public void For_IgnoresAReportedStatusOnceTheSessionIsGone()
    {
        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, [], Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.NotStarted));
    }

    [Test]
    public void For_CountsASessionThatRanOvernightAndFinishedThisMorning()
    {
        var ended = Now.AddHours(-4);
        var overnight = Run("tailhawk", Now.AddDays(-1).AddHours(-2)) with { EndedUtc = ended };

        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, [overnight], Now);

        Assert.Multiple(() =>
        {
            Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.Ended),
                "it was working this morning, whatever day it was started on");
            Assert.That(state.Since, Is.EqualTo(ended));
        });
    }

    [Test]
    public void For_StillIgnoresARunThatWasOverBeforeTodayBegan()
    {
        var yesterday = Run("tailhawk", Now.AddDays(-1).AddHours(-2))
            with { EndedUtc = Now.AddDays(-1), ExitReason = SessionExitReason.ClosedCleanly };

        Assert.That(CardLifecycle.For("tailhawk", "busy", isLive: false, [yesterday], Now).Lifecycle,
            Is.EqualTo(SessionLifecycle.NotStarted));
    }

    [Test]
    public void For_PrefersTodaysOwnRunToAnOvernightOneThatOutlastedIt()
    {
        var ended = Now.AddMinutes(-20);
        IReadOnlyList<SessionRun> runs =
        [
            Run("tailhawk", Now.AddDays(-1)) with { EndedUtc = Now.AddHours(-6) },
            Run("tailhawk", Now.AddHours(-1)) with { EndedUtc = ended },
        ];

        Assert.That(CardLifecycle.For("tailhawk", "busy", isLive: false, runs, Now).Since, Is.EqualTo(ended));
    }

    [Test]
    public void For_NotStartedToday_CarriesWhenTheLastRunEnded()
    {
        var ended = Now.AddDays(-2);
        var runs = new[]
        {
            Run("tailhawk", Now.AddDays(-9)) with { EndedUtc = Now.AddDays(-8) },
            Run("tailhawk", Now.AddDays(-5)) with { EndedUtc = ended },
        };

        var state = CardLifecycle.For("tailhawk", "busy", isLive: false, runs, Now);

        Assert.That(state.Lifecycle, Is.EqualTo(SessionLifecycle.NotStarted));
        Assert.That(state.LastExitedUtc, Is.EqualTo(ended));
        Assert.That(state.LastStartedUtc, Is.EqualTo(Now.AddDays(-5)));
    }

    [Test]
    public void AnIdleSessionWithAQuestionOpen_WaitsForTheOwner()
    {
        Assert.That(CardLifecycle.For("tailhawk", "idle", isLive: true, [], Now, hasOpenQuestion: true).Lifecycle,
            Is.EqualTo(SessionLifecycle.NeedsAttention), "a question asked in prose leaves the session idle, like finished work");
    }

    [Test]
    public void ABusySessionWithAQuestionOpen_IsStillBusy()
    {
        Assert.That(CardLifecycle.For("tailhawk", "busy", isLive: true, [], Now, hasOpenQuestion: true).Lifecycle,
            Is.EqualTo(SessionLifecycle.Running));
    }

    [Test]
    public void NotStartedLine_SaysWhenItLastExited()
    {
        Assert.That(CardLifecycle.NotStartedLine(Now.AddHours(-3), Now.AddDays(-4), Now),
            Is.EqualTo("not started today · last exited 3h ago"));
    }

    [Test]
    public void NotStartedLine_FallsBackToWhenItLastStartedWhenNoEndingWasRecorded()
    {
        Assert.That(CardLifecycle.NotStartedLine(null, Now.AddMinutes(-20), Now),
            Is.EqualTo("not started today · last started 20m ago"));
    }

    [Test]
    public void NotStartedLine_ForAWorkstreamThatHasNeverRun()
    {
        Assert.That(CardLifecycle.NotStartedLine(null, null, Now), Is.EqualTo("never started"));
    }

    [Test]
    public void NotStartedLine_OlderThanAWeekGivesTheDate()
    {
        Assert.That(CardLifecycle.NotStartedLine(Now.AddDays(-20), null, Now), Does.StartWith("not started today · last exited ").And.Contain("Aug"));
    }
}
