using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Liveness;

namespace Theseus.Tests.Liveness;

[TestFixture]
public class SleepLogTests
{
    private static readonly DateTimeOffset T0 = Lines.T0;

    private string _folder = null!;

    private string FilePath => Path.Combine(_folder, "power", SleepLog.FileName);

    [SetUp]
    public void SetUp() => _folder = Lines.TempFolder("sleep");

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void PathIn_IsSleepJsonlInThePowerFolderOfTheDataFolder()
    {
        TheseusPaths paths = new(Path.Combine(_folder, "data"), Path.Combine(_folder, "claude"));

        Assert.That(SleepLog.PathIn(paths), Is.EqualTo(Path.Combine(_folder, "data", "power", "sleep.jsonl")));
    }

    [Test]
    public async Task RecordAsync_AppendsOneLineWithStartAndEndAsIsoUtcStrings()
    {
        SleepLog log = new(FilePath);

        await log.RecordAsync(new SleepInterval(T0, T0.AddHours(3).AddMinutes(40), SleepInterval.PowerSource), CancellationToken.None);

        string[] lines = File.ReadAllText(FilePath).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        using JsonDocument line = JsonDocument.Parse(lines.Single());

        Assert.Multiple(() =>
        {
            Assert.That(line.RootElement.GetProperty("start").GetString(), Is.EqualTo("2030-01-02T09:00:00.0000000Z"));
            Assert.That(line.RootElement.GetProperty("end").GetString(), Is.EqualTo("2030-01-02T12:40:00.0000000Z"));
            Assert.That(line.RootElement.GetProperty("source").GetString(), Is.EqualTo("power"));
            Assert.That(File.ReadAllText(FilePath), Does.EndWith("}\n"));
        });
    }

    [Test]
    public async Task RecordAsync_KeepsOneOfTwoReportsOfTheSameSleep()
    {
        SleepLog log = new(FilePath);

        bool first = await log.RecordAsync(new SleepInterval(T0, T0.AddHours(1), SleepInterval.ClockGapSource), CancellationToken.None);
        bool second = await log.RecordAsync(new SleepInterval(T0.AddSeconds(10), T0.AddHours(1).AddSeconds(5), SleepInterval.PowerSource), CancellationToken.None);

        Assert.That((first, second), Is.EqualTo((true, false)));
        Assert.That(File.ReadAllLines(FilePath), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task AwakeBetweenAsync_IsTheWholeSpanWithNoSleep()
    {
        SleepLog log = new(FilePath);

        Assert.That(await log.AwakeBetweenAsync(T0, T0.AddMinutes(25), CancellationToken.None), Is.EqualTo(TimeSpan.FromMinutes(25)));
    }

    [Test]
    public async Task AwakeBetweenAsync_SubtractsOneSleepInsideTheSpan()
    {
        SleepLog log = new(FilePath);
        await log.RecordAsync(new SleepInterval(T0.AddMinutes(10), T0.AddMinutes(70), SleepInterval.PowerSource), CancellationToken.None);

        Assert.That(await log.AwakeBetweenAsync(T0, T0.AddMinutes(80), CancellationToken.None), Is.EqualTo(TimeSpan.FromMinutes(20)));
    }

    [Test]
    public async Task AwakeBetweenAsync_SubtractsSeveralSleeps()
    {
        SleepLog log = new(FilePath);
        await log.RecordAsync(new SleepInterval(T0.AddMinutes(10), T0.AddMinutes(20), SleepInterval.PowerSource), CancellationToken.None);
        await log.RecordAsync(new SleepInterval(T0.AddMinutes(30), T0.AddMinutes(60), SleepInterval.PowerSource), CancellationToken.None);
        await log.RecordAsync(new SleepInterval(T0.AddHours(5), T0.AddHours(6), SleepInterval.PowerSource), CancellationToken.None);

        Assert.That(await log.AwakeBetweenAsync(T0, T0.AddMinutes(90), CancellationToken.None), Is.EqualTo(TimeSpan.FromMinutes(50)));
    }

    [Test]
    public async Task AwakeBetweenAsync_SubtractsOnlyThePartOfAStraddlingSleepInsideTheSpan()
    {
        SleepLog log = new(FilePath);
        await log.RecordAsync(new SleepInterval(T0.AddMinutes(-30), T0.AddMinutes(15), SleepInterval.PowerSource), CancellationToken.None);
        await log.RecordAsync(new SleepInterval(T0.AddMinutes(50), T0.AddMinutes(120), SleepInterval.PowerSource), CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(await log.AwakeBetweenAsync(T0, T0.AddMinutes(60), CancellationToken.None), Is.EqualTo(TimeSpan.FromMinutes(35)));
            Assert.That(await log.AwakeBetweenAsync(T0.AddMinutes(-10), T0.AddMinutes(5), CancellationToken.None), Is.EqualTo(TimeSpan.Zero));
            Assert.That(await log.AwakeBetweenAsync(T0.AddMinutes(5), T0, CancellationToken.None), Is.EqualTo(TimeSpan.Zero));
        });
    }

    [Test]
    public async Task AwakeBetweenAsync_CountsOverlappingLinesFromAnotherWriterOnce()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath,
            SleepLog.Line(new SleepInterval(T0.AddMinutes(10), T0.AddMinutes(40), "power")) + "\n"
            + SleepLog.Line(new SleepInterval(T0.AddMinutes(20), T0.AddMinutes(50), "clock-gap")) + "\n");
        SleepLog log = new(FilePath);

        Assert.That(await log.AwakeBetweenAsync(T0, T0.AddMinutes(60), CancellationToken.None), Is.EqualTo(TimeSpan.FromMinutes(20)));
    }

    [Test]
    public async Task OverlappingAsync_ReadsTheFileOnceAndAnswersLaterFromMemory()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"start":"2030-01-02T09:10:00Z","end":"2030-01-02T09:20:00Z"}""" + "\n");
        SleepLog log = new(FilePath);

        IReadOnlyList<SleepInterval> first = await log.OverlappingAsync(T0, T0.AddHours(1), CancellationToken.None);
        File.WriteAllText(FilePath, "not json\n");
        IReadOnlyList<SleepInterval> second = await log.OverlappingAsync(T0, T0.AddHours(1), CancellationToken.None);

        Assert.That(first.Single(), Is.EqualTo(new SleepInterval(T0.AddMinutes(10), T0.AddMinutes(20), "unknown")));
        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public void OverlappingAsync_OfAFileWithAnUnreadableLineFailsNamingTheFileAndLine()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath,
            """{"start":"2030-01-02T09:10:00Z","end":"2030-01-02T09:20:00Z"}""" + "\n" + """{"begin":"2030-01-02T09:10:00Z"}""" + "\n");
        SleepLog log = new(FilePath);

        InvalidDataException thrown = Assert.ThrowsAsync<InvalidDataException>(
            () => log.OverlappingAsync(T0, T0.AddHours(1), CancellationToken.None))!;

        Assert.That(thrown.Message, Does.Contain(FilePath).And.Contain("line 2").And.Contain("\"start\""));
    }

    [Test]
    public async Task ReadFileAsync_LeavesALastLineWithoutItsNewlineForLater()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"start":"2030-01-02T09:10:00Z","end":"2030-01-02T09:20:00Z"}""" + "\n" + """{"start":"2030-01""");

        Assert.That(await SleepLog.ReadFileAsync(FilePath, CancellationToken.None), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RecordAsync_WhileAnotherReaderReadsTheFileLosesNothingAndTheReaderNeverFails()
    {
        SleepLog log = new(FilePath);
        using CancellationTokenSource stop = new();
        int reads = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

        Task reader = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await SleepLog.ReadFileAsync(FilePath, CancellationToken.None);
                Interlocked.Increment(ref reads);
            }
        });

        await Task.WhenAll(Enumerable.Range(0, 40).Select(index => Task.Run(() =>
            log.RecordAsync(new SleepInterval(T0.AddHours(index), T0.AddHours(index).AddMinutes(30), "power"), CancellationToken.None))));
        await stop.CancelAsync();
        await reader;

        Assert.That(await SleepLog.ReadFileAsync(FilePath, CancellationToken.None), Has.Count.EqualTo(40));
        Assert.That(reads, Is.GreaterThan(0));
    }

    [Test]
    public void RecordAsync_RefusesASleepThatEndsBeforeItStarts()
    {
        SleepLog log = new(FilePath);

        Assert.ThrowsAsync<ArgumentException>(() => log.RecordAsync(new SleepInterval(T0, T0, "power"), CancellationToken.None));
    }
}
