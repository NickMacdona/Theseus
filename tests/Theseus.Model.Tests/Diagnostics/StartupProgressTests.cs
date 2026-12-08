using Theseus.Model.Diagnostics;

namespace Theseus.Tests.Diagnostics;

[TestFixture]
public class StartupProgressTests
{
    private ManualClock _clock = null!;

    [SetUp]
    public void SetUp() => _clock = new ManualClock();

    [Test]
    public void TheSplashLine_SaysWhatStartUpIsDoingNow()
    {
        StartupProgress progress = new StartupProgress(_clock);

        progress.Doing("Reading your projects…");

        Assert.That(progress.Line, Is.EqualTo("Reading your projects…"));
    }

    [Test]
    public void AQuickStart_SaysNothingAboutWaiting()
    {
        StartupProgress progress = new StartupProgress(_clock);
        progress.Doing("Reading your projects…");
        _clock.Advance(TimeSpan.FromSeconds(9));

        Assert.That(progress.Waiting, Is.Empty);
    }

    [Test]
    public void AStartPastTenSeconds_SaysHowLongItHasWaitedOnTheCurrentStep()
    {
        StartupProgress progress = new StartupProgress(_clock);
        _clock.Advance(TimeSpan.FromSeconds(4));
        progress.Doing("Reading your projects…");
        _clock.Advance(TimeSpan.FromSeconds(8));

        Assert.That(progress.Waiting, Is.EqualTo("Taking longer than usual: waiting on this for 8 s, 12 s since Theseus started."));
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 5, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
