using Theseus.Model.Diagnostics;

namespace Theseus.Tests.Diagnostics;

[TestFixture]
public class UiLagHeartbeatTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private SteppedTimeProvider _time = new();
    private RecordingStepLog _log = new();

    [SetUp]
    public void Fresh()
    {
        _time = new SteppedTimeProvider();
        _log = new RecordingStepLog();
    }

    private (UiLagHeartbeat Heartbeat, StepTimer Steps) Make()
    {
        StepTimer steps = new(_time, _log);

        return (new UiLagHeartbeat(_time, steps, _log, Interval, TimeSpan.FromMilliseconds(100)), steps);
    }

    [Test]
    public void ATickOnTime_LogsNothing()
    {
        (UiLagHeartbeat heartbeat, _) = Make();

        heartbeat.Tick();
        _time.Advance(Interval + TimeSpan.FromMilliseconds(60));
        heartbeat.Tick();

        Assert.That(_log.Stalls, Is.Empty);
        Assert.That(heartbeat.Longest, Is.EqualTo(TimeSpan.FromMilliseconds(60)));
    }

    [Test]
    public void ATickLateByMoreThanTheThreshold_LogsTheLag_AndTheStepThatHeldTheThread()
    {
        (UiLagHeartbeat heartbeat, StepTimer steps) = Make();

        heartbeat.Tick();
        steps.Time("projects", () => _time.Advance(340));
        _time.Advance(10);
        heartbeat.Tick();

        Assert.That(_log.Stalls, Has.Count.EqualTo(1));
        Assert.That(_log.Stalls[0].Lag, Is.EqualTo(TimeSpan.FromMilliseconds(250)));
        Assert.That(_log.Stalls[0].Step?.Name, Is.EqualTo("projects"));
        Assert.That(heartbeat.Longest, Is.EqualTo(TimeSpan.FromMilliseconds(250)));
    }

    [Test]
    public void AStall_OutsideAnyTimedStep_IsStillLogged_WithNoStep()
    {
        (UiLagHeartbeat heartbeat, _) = Make();

        heartbeat.Tick();
        _time.Advance(400);
        heartbeat.Tick();

        Assert.That(_log.Stalls.Single().Step, Is.Null);
    }

    [Test]
    public void AStepBeforeAQuietTick_IsNotBlamedForALaterStall()
    {
        (UiLagHeartbeat heartbeat, StepTimer steps) = Make();

        heartbeat.Tick();
        steps.Time("board", () => _time.Advance(50));
        _time.Advance(50);
        heartbeat.Tick();
        _time.Advance(400);
        heartbeat.Tick();

        Assert.That(_log.Stalls.Single().Step, Is.Null);
    }

    [Test]
    public void ATickAfterTheMachineResumes_IsNotAStall()
    {
        (UiLagHeartbeat heartbeat, _) = Make();

        heartbeat.Tick();
        _time.Advance(TimeSpan.FromHours(8));
        heartbeat.Resume();
        heartbeat.Tick();
        _time.Advance(Interval);
        heartbeat.Tick();

        Assert.That(_log.Stalls, Is.Empty);
        Assert.That(heartbeat.Longest, Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public void TheFirstTick_OnlyStartsTheClock()
    {
        (UiLagHeartbeat heartbeat, _) = Make();
        _time.Advance(5000);

        heartbeat.Tick();

        Assert.That(_log.Stalls, Is.Empty);
    }
}
