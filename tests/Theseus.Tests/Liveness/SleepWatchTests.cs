using Theseus.Core.Liveness;

namespace Theseus.Tests.Liveness;

[TestFixture]
public class SleepWatchTests
{
    private static readonly DateTimeOffset T0 = Lines.T0;

    private string _folder = null!;
    private ManualClock _clock = null!;
    private FakePower _power = null!;
    private SleepLog _log = null!;
    private SleepWatch _watch = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Lines.TempFolder("watch");
        _clock = new ManualClock(T0);
        _power = new FakePower();
        _log = new SleepLog(Path.Combine(_folder, SleepLog.FileName));
        _watch = new SleepWatch(_log, _clock, Lines.Settings, TimeZoneInfo.Utc);
        _watch.Attach(_power);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public async Task Power_ASuspendAndResumeAloneRecordTheSleepAndOneNotice()
    {
        _watch.Tick();
        _clock.Advance(TimeSpan.FromSeconds(5));
        _power.Raise(PowerTransition.Suspend);
        _clock.UtcNow = T0.AddHours(12).AddMinutes(11);
        _power.Raise(PowerTransition.Resume);

        IReadOnlyList<string> notices = await _watch.FlushAsync(CancellationToken.None);

        Assert.That(await Recorded(), Is.EqualTo(new[] { new SleepInterval(T0.AddSeconds(5), T0.AddHours(12).AddMinutes(11), "power") }));
        Assert.That(notices, Is.EqualTo(new[] { "The machine was asleep for 12h 10m (09:00 to 21:11)." }));
    }

    [Test]
    public async Task Tick_AGapWellBeyondTheIntervalAloneRecordsTheSleep()
    {
        _watch.Tick();
        _clock.Advance(TimeSpan.FromHours(3).Add(TimeSpan.FromMinutes(40)));
        _watch.Tick();

        IReadOnlyList<string> notices = await _watch.FlushAsync(CancellationToken.None);

        Assert.That(await Recorded(), Is.EqualTo(new[] { new SleepInterval(T0, T0.AddHours(3).AddMinutes(40), "clock-gap") }));
        Assert.That(notices, Is.EqualTo(new[] { "The machine was asleep for 3h 40m (09:00 to 12:40)." }));
    }

    [Test]
    public async Task Tick_ALateTickWithinTheToleranceIsNotSleep()
    {
        _watch.Tick();
        _clock.Advance(Lines.Settings.GapTickInterval + Lines.Settings.GapTolerance);
        _watch.Tick();

        Assert.That(await _watch.FlushAsync(CancellationToken.None), Is.Empty);
        Assert.That(await Recorded(), Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task BothSources_ReportingTheSameSleepRecordItOnce(bool tickFirst)
    {
        _watch.Tick();
        _clock.Advance(TimeSpan.FromSeconds(3));
        _power.Raise(PowerTransition.Suspend);
        _clock.UtcNow = T0.AddHours(2);

        if (tickFirst)
        {
            _watch.Tick();
            _clock.Advance(TimeSpan.FromSeconds(1));
            _power.Raise(PowerTransition.Resume);
        }
        else
        {
            _power.Raise(PowerTransition.Resume);
            _clock.Advance(TimeSpan.FromSeconds(1));
            _watch.Tick();
        }

        IReadOnlyList<string> notices = await _watch.FlushAsync(CancellationToken.None);

        Assert.That(await Recorded(), Has.Count.EqualTo(1));
        Assert.That(notices, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task BothSources_FlushedSeparatelyStillRecordTheSleepOnce()
    {
        _watch.Tick();
        _power.Raise(PowerTransition.Suspend);
        _clock.UtcNow = T0.AddHours(2);
        _power.Raise(PowerTransition.Resume);
        IReadOnlyList<string> first = await _watch.FlushAsync(CancellationToken.None);
        _watch.Tick();
        IReadOnlyList<string> second = await _watch.FlushAsync(CancellationToken.None);

        Assert.That((first.Count, second.Count), Is.EqualTo((1, 0)));
        Assert.That(await Recorded(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Power_ASuspendThatNeverHappenedIsForgottenOnceTheClockRunsPastIt()
    {
        _watch.Tick();
        _power.Raise(PowerTransition.Suspend);

        for (int tick = 0; tick < 8; tick++)
        {
            _clock.Advance(Lines.Settings.GapTickInterval);
            _watch.Tick();
        }

        _clock.Advance(TimeSpan.FromSeconds(1));
        _power.Raise(PowerTransition.Resume);

        Assert.That(await _watch.FlushAsync(CancellationToken.None), Is.Empty);
    }

    [Test]
    public void SleepNotice_NamesTheDaysWhenTheSleepCrossesMidnight()
    {
        SleepInterval sleep = new(new DateTimeOffset(2030, 1, 7, 17, 31, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 8, 9, 2, 0, TimeSpan.Zero), "power");

        Assert.That(LivenessText.SleepNotice(sleep, TimeZoneInfo.Utc),
            Is.EqualTo("The machine was asleep for 15h 31m (Mon 17:31 to Tue 09:02)."));
    }

    private Task<IReadOnlyList<SleepInterval>> Recorded() => _log.OverlappingAsync(T0.AddDays(-1), T0.AddDays(1), CancellationToken.None);
}
