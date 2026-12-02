using Theseus.Model.Diagnostics;

namespace Theseus.Tests.Diagnostics;

[TestFixture]
public class StepTimerTests
{
    private SteppedTimeProvider _time = new();
    private RecordingStepLog _log = new();

    [SetUp]
    public void Fresh()
    {
        _time = new SteppedTimeProvider();
        _log = new RecordingStepLog();
    }

    private StepTimer Timer() => new(_time, _log);

    [Test]
    public void APass_LogsEachStepAtDebug_AndOneSummaryWithEveryStep()
    {
        StepTimer timer = Timer();

        timer.Pass("Refresh", () =>
        {
            timer.Time("board", () => _time.Advance(120));
            timer.Time("sessions", () => _time.Advance(30));
        });

        Assert.That(_log.Steps.Select(each => $"{each.Pass}/{each.Step.Name}/{each.Step.Took.TotalMilliseconds}"),
            Is.EqualTo(new[] { "Refresh/board/120", "Refresh/sessions/30" }));
        Assert.That(_log.Passes, Has.Count.EqualTo(1));
        Assert.That(_log.Passes[0].Pass, Is.EqualTo("Refresh"));
        Assert.That(_log.Passes[0].Took, Is.EqualTo(TimeSpan.FromMilliseconds(150)));
        Assert.That(_log.Passes[0].Steps.Select(step => step.Name), Is.EqualTo(new[] { "board", "sessions" }));
    }

    [Test]
    public void AStep_ThatThrows_IsStillTimed_AndThePassStillEnds()
    {
        StepTimer timer = Timer();

        Assert.Throws<InvalidOperationException>(() => timer.Pass("Refresh", () => timer.Time("board", () =>
        {
            _time.Advance(40);
            throw new InvalidOperationException("unreadable");
        })));

        Assert.That(_log.Steps.Single().Step.Took, Is.EqualTo(TimeSpan.FromMilliseconds(40)));
        Assert.That(_log.Passes, Has.Count.EqualTo(1));
        Assert.That(timer.Running, Is.Null);
    }

    [Test]
    public void Running_NamesTheInnermostStep_WhileItRuns()
    {
        StepTimer timer = Timer();
        string? seen = null;

        timer.Time("projects", () => timer.Time("catalog", () => seen = timer.Running));

        Assert.That(seen, Is.EqualTo("catalog"));
        Assert.That(timer.Running, Is.Null);
    }

    [Test]
    public void Marks_TimeEachPhaseFromTheLastOne_WithoutCountingANestedPassTwice()
    {
        StepTimer timer = Timer();

        timer.Begin("Start-up");
        _time.Advance(50);
        timer.Mark("settings read");
        timer.Pass("Refresh", () => timer.Time("board", () => _time.Advance(200)));
        _time.Advance(10);
        timer.Mark("window shown");
        IReadOnlyList<StepTime> phases = timer.End();

        Assert.That(phases.Select(phase => $"{phase.Name}={phase.Took.TotalMilliseconds}"),
            Is.EqualTo(new[] { "settings read=50", "Refresh=200", "window shown=10" }));
        Assert.That(_log.Passes.Last().Took, Is.EqualTo(TimeSpan.FromMilliseconds(260)));
    }

    [Test]
    public void TakeLongest_GivesTheLongestStepSinceItWasLastAsked_ThenForgetsIt()
    {
        StepTimer timer = Timer();

        timer.Time("board", () => _time.Advance(20));
        timer.Time("projects", () => _time.Advance(300));
        timer.Time("regroup", () => _time.Advance(5));

        Assert.That(timer.TakeLongest()?.Name, Is.EqualTo("projects"));
        Assert.That(timer.TakeLongest(), Is.Null);
    }

    [Test]
    public void TakeLongest_IsTheInnermostStep_NotTheStepThatHoldsIt()
    {
        StepTimer timer = Timer();

        timer.Time("projects", () =>
        {
            _time.Advance(10);
            timer.Time("catalog", () => _time.Advance(300));
        });

        Assert.That(timer.TakeLongest()?.Name, Is.EqualTo("projects › catalog"));
    }

    [Test]
    public void ANamedPass_EndedWhileAnotherIsOpenInsideIt_LeavesTheInnerPassToEndItself()
    {
        StepTimer timer = Timer();

        timer.Begin("Start-up");
        timer.Begin("Refresh");
        _time.Advance(30);
        timer.Mark("interactive", "Start-up");
        timer.End("Start-up");
        timer.Time("board", () => _time.Advance(20));
        IReadOnlyList<StepTime> refresh = timer.End();

        Assert.That(_log.Passes.Select(pass => pass.Pass), Is.EqualTo(new[] { "Start-up", "Refresh" }));
        Assert.That(refresh.Select(step => step.Name), Is.EqualTo(new[] { "board" }));
        Assert.That(_log.Passes[0].Steps.Select(step => step.Name), Is.EqualTo(new[] { "interactive" }));
    }

    [Test]
    public void End_OfAPassNotOpen_IsRefused()
    {
        StepTimer timer = Timer();
        timer.Begin("Refresh");

        Assert.Throws<InvalidOperationException>(() => timer.End("Start-up"));
    }

    [Test]
    public void End_WithNoPassBegun_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => Timer().End());
    }
}
