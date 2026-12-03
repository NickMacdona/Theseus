using Theseus.Model.Resources;

namespace Theseus.Tests.Resources;

/// <summary>
/// Two process tables a few seconds apart give each process's rates, and a session is its Claude Code
/// process plus everything started beneath it.
/// </summary>
[TestFixture]
public class ResourceSamplerTests
{
    private static readonly DateTimeOffset First = new(2026, 11, 6, 21, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Second = First.AddSeconds(5);
    private static readonly long Old = First.AddMinutes(-30).ToFileTime();
    private static readonly long Older = First.AddHours(-2).ToFileTime();

    private const long Second1 = TimeSpan.TicksPerSecond;
    private const long Mb = 1L << 20;

    [Test]
    public void TheFirstReading_HasNoRates_ButCountsProcessesAndMemory()
    {
        ResourceSampler sampler = new ResourceSampler(4);

        ResourceReading reading = sampler.Take(Table(First, 0, 0, Claude(100, cpu: 0, io: 0), Child(200, 100, "bash")), [100]);
        SessionResources session = reading.Session(100)!;

        Assert.That(reading.HasRates, Is.False);
        Assert.That(session.ProcessCount, Is.EqualTo(2));
        Assert.That(session.PrivateBytes, Is.EqualTo(300 * Mb));
        Assert.That(session.CpuPercent, Is.Zero);
    }

    [Test]
    public void ProcessorTimeAndIo_AreRatesOverTheGapBetweenReadings_AsAShareOfTheWholeMachine()
    {
        ResourceSampler sampler = new ResourceSampler(4);
        sampler.Take(Table(First, 0, 0, Claude(100, cpu: 10 * Second1, io: 1000)), [100]);

        ResourceReading reading = sampler.Take(Table(Second, 0, 0, Claude(100, cpu: 12 * Second1, io: 1500)), [100]);
        SessionResources session = reading.Session(100)!;

        Assert.That(reading.HasRates, Is.True);
        Assert.That(session.CpuPercent, Is.EqualTo(10).Within(0.001), "2s of processor time in 5s on 4 processors");
        Assert.That(session.IoPerSecond, Is.EqualTo(100).Within(0.001));
    }

    [Test]
    public void ASessionsTree_TakesEveryDescendant_AndNothingElse()
    {
        ResourceSampler sampler = new ResourceSampler(4);

        ResourceReading reading = sampler.Take(Table(First, 0, 0,
            Claude(100, 0, 0),
            Child(200, 100, "bash"),
            Child(300, 200, "dotnet"),
            Child(400, 300, "testhost"),
            Child(500, 999, "chrome")), [100]);

        Assert.That(reading.Session(100)!.ProcessCount, Is.EqualTo(4));
    }

    [Test]
    public void AProcessThatNamesAReusedIdAsItsParent_IsNotTakenIntoTheTree()
    {
        ResourceSampler sampler = new ResourceSampler(4);

        ResourceReading reading = sampler.Take(Table(First, 0, 0,
            Claude(100, 0, 0),
            new ProcessCounters(600, 100, "stale", Older, 0, 50 * Mb, 0)), [100]);

        Assert.That(reading.Session(100)!.ProcessCount, Is.EqualTo(1), "it started before the session did, so its parent was another process");
    }

    [Test]
    public void AProcessStartedBetweenReadings_CountsEverythingItHasUsed()
    {
        ResourceSampler sampler = new ResourceSampler(1);
        sampler.Take(Table(First, 0, 0, Claude(100, 0, 0)), [100]);

        long born = First.AddSeconds(2).ToFileTime();
        ResourceReading reading = sampler.Take(Table(Second, 0, 0,
            Claude(100, 0, 0),
            new ProcessCounters(700, 100, "dotnet", born, Second1, 10 * Mb, 50)), [100]);

        Assert.That(reading.Session(100)!.CpuPercent, Is.EqualTo(20).Within(0.001));
        Assert.That(reading.Session(100)!.IoPerSecond, Is.EqualTo(10).Within(0.001));
    }

    [Test]
    public void AnIdReusedBetweenReadings_IsNotComparedWithTheProcessThatHadItBefore()
    {
        ResourceSampler sampler = new ResourceSampler(1);
        sampler.Take(Table(First, 0, 0, Claude(100, 0, 0), new ProcessCounters(800, 100, "node", Old, 100 * Second1, Mb, 0)), [100]);

        ResourceReading reading = sampler.Take(Table(Second, 0, 0,
            Claude(100, 0, 0),
            new ProcessCounters(800, 100, "node", Old + 1, 101 * Second1, Mb, 0)), [100]);

        Assert.That(reading.Session(100)!.CpuPercent, Is.Zero, "a different process, already running before the first reading, has no rate yet");
    }

    [Test]
    public void TheMachine_ShowsHowBusyItIs_AndWhatDefenderDockerAndTheSessionsUse()
    {
        ResourceSampler sampler = new ResourceSampler(2);
        sampler.Take(Table(First, idle: 0, total: 0,
            Claude(100, 0, 0),
            new ProcessCounters(10, 4, "MsMpEng", Older, 0, 0, 0),
            new ProcessCounters(11, 4, "vmmemWSL", Older, 0, 0, 0)), [100]);

        ResourceReading reading = sampler.Take(Table(Second, idle: 4 * Second1, total: 10 * Second1,
            Claude(100, Second1, 0),
            new ProcessCounters(10, 4, "MsMpEng", Older, 2 * Second1, 0, 0),
            new ProcessCounters(11, 4, "vmmemWSL", Older, 3 * Second1, 0, 0)), [100]);

        Assert.That(reading.Machine.CpuPercent, Is.EqualTo(60).Within(0.001));
        Assert.That(reading.Machine.DefenderPercent, Is.EqualTo(20).Within(0.001));
        Assert.That(reading.Machine.DockerPercent, Is.EqualTo(30).Within(0.001));
        Assert.That(reading.Machine.SessionsPercent, Is.EqualTo(10).Within(0.001));
    }

    [Test]
    public void TheDefenderShare_IncludesTheDefenderForEndpointSensor()
    {
        ResourceSampler sampler = new ResourceSampler(1);
        sampler.Take(Table(First, idle: 0, total: 0,
            new ProcessCounters(10, 4, "MsMpEng", Older, 0, 0, 0),
            new ProcessCounters(12, 4, "MsSense", Older, 0, 0, 0),
            new ProcessCounters(13, 4, "SenseNDR", Older, 0, 0, 0)), []);

        ResourceReading reading = sampler.Take(Table(Second, idle: 0, total: 10 * Second1,
            new ProcessCounters(10, 4, "MsMpEng", Older, Second1, 0, 0),
            new ProcessCounters(12, 4, "MsSense", Older, Second1, 0, 0),
            new ProcessCounters(13, 4, "SenseNDR", Older, Second1, 0, 0)), []);

        Assert.That(reading.Machine.DefenderPercent, Is.EqualTo(60).Within(0.001), "3s of processor time in 5s on 1 processor");
    }

    [Test]
    public void ASessionWhoseProcessHasGone_HasNoReading()
    {
        ResourceReading reading = new ResourceSampler(4).Take(Table(First, 0, 0, Claude(100, 0, 0)), [100]);

        Assert.That(reading.Session(555), Is.Null);
        Assert.That(reading.Session(null), Is.Null);
    }

    [Test]
    public void TheBusiest_GroupProcessesOfOneName_BusiestFirst()
    {
        ResourceSampler sampler = new ResourceSampler(1);
        sampler.Take(Table(First, 0, 0, Claude(100, 0, 0), Child(200, 100, "dotnet"), Child(201, 100, "dotnet")), [100]);

        ResourceReading reading = sampler.Take(Table(Second, 0, 0,
            Claude(100, 0, 0),
            Child(200, 100, "dotnet", cpu: Second1),
            Child(201, 100, "dotnet", cpu: Second1)), [100]);
        IReadOnlyList<ProcessShare> busiest = reading.Session(100)!.Busiest;

        Assert.That(busiest[0].Name, Is.EqualTo("dotnet ×2"));
        Assert.That(busiest[0].CpuPercent, Is.EqualTo(40).Within(0.001));
        Assert.That(busiest[1].Name, Is.EqualTo("claude"));
    }

    private static ProcessTable Table(DateTimeOffset at, long idle, long total, params ProcessCounters[] processes) =>
        new(at, processes, idle, total);

    private static ProcessCounters Claude(int id, long cpu, long io) =>
        new(id, 1, "claude", Old, cpu, 200 * Mb, io);

    private static ProcessCounters Child(int id, int parent, string name, long cpu = 0) =>
        new(id, parent, name, Old + id, cpu, 100 * Mb, 0);
}
