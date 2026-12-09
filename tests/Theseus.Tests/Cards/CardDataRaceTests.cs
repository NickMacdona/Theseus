using Theseus.Core.Cards;

namespace Theseus.Tests.Cards;

/// <summary>Reads racing a replace: each must succeed and see one whole value, the old or the new.</summary>
[TestFixture]
public class CardDataRaceTests
{
    private const int Writes = 400;
    private const int Readers = 6;

    private string _root = string.Empty;

    [SetUp]
    public void SetUp() => _root = Path.Combine(Path.GetTempPath(), $"theseus-cardrace-{Guid.NewGuid():N}");

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task ReadAsync_SeesOneWholeValueWhileTheSectionIsReplacedOverAndOver(CancellationToken cancellationToken)
    {
        CardDataStore store = new(_root);
        await store.WriteAsync("card-one", "sample", Value(0), cancellationToken);
        using CancellationTokenSource writing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        Task<int>[] readers =
        [
            .. Enumerable.Range(0, Readers).Select(_ => Task.Run(async () =>
            {
                int reads = 0;
                int last = 0;

                while (!writing.IsCancellationRequested)
                {
                    Sample? read = await store.ReadAsync<Sample>("card-one", "sample", cancellationToken);

                    Assert.That(read, Is.Not.Null, "the section went missing during a replace");
                    Assert.That(read!.Padding, Is.EqualTo(Padding(read.Number)), "a read saw part of a value");
                    Assert.That(read.Number, Is.GreaterThanOrEqualTo(last), "a read went back to an older value");

                    last = read.Number;
                    reads++;
                }

                return reads;
            })),
        ];

        try
        {
            for (int number = 1; number <= Writes; number++)
            {
                await store.WriteAsync("card-one", "sample", Value(number), cancellationToken);
            }
        }
        finally
        {
            await writing.CancelAsync();
        }

        int[] counts = await Task.WhenAll(readers);

        Assert.That(counts, Is.All.GreaterThan(0));
        Assert.That((await store.ReadAsync<Sample>("card-one", "sample", cancellationToken))!.Number, Is.EqualTo(Writes));
    }

    [Test]
    public async Task WriteAsync_ReplacesASectionAReaderIsHoldingOpenAndTheReaderKeepsTheOldValue()
    {
        CardDataStore store = new(_root);
        await store.WriteAsync("card-one", "sample", Value(1), CancellationToken.None);
        string path = Path.Combine(_root, "card-one", "sample.json");

        await using FileStream held = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(held);
        char[] start = new char[16];
        await reader.ReadBlockAsync(start);

        await store.WriteAsync("card-one", "sample", Value(2), CancellationToken.None);

        string rest = await reader.ReadToEndAsync();

        Assert.That((await store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None))!.Number, Is.EqualTo(2));
        Assert.That(new string(start) + rest, Does.Contain(Padding(1)), "the open handle goes on reading the version it opened");
        Assert.That(Directory.GetFiles(Path.Combine(_root, "card-one")).Select(Path.GetFileName),
            Is.EqualTo(new[] { "sample.json" }));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task ReadAsync_OfTheLogSeesOnlyWholeEntriesInOrderWhileEntriesAreAppended(CancellationToken cancellationToken)
    {
        const int Entries = 400;
        CardLog log = new(_root);
        await log.AppendAsync("card-one", Entry(0), cancellationToken);
        using CancellationTokenSource appending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        Task<int>[] readers =
        [
            .. Enumerable.Range(0, Readers).Select(_ => Task.Run(async () =>
            {
                int reads = 0;
                int last = 0;

                while (!appending.IsCancellationRequested)
                {
                    int expected = 0;

                    await foreach (CardLogEntry entry in log.ReadAsync("card-one", cancellationToken))
                    {
                        Assert.That(entry, Is.EqualTo(Entry(expected)), "an entry was torn or out of order");
                        expected++;
                    }

                    Assert.That(expected, Is.GreaterThanOrEqualTo(Math.Max(last, 1)), "the log went backwards");
                    last = expected;
                    reads++;
                }

                return reads;
            })),
        ];

        try
        {
            for (int number = 1; number < Entries; number++)
            {
                await log.AppendAsync("card-one", Entry(number), cancellationToken);
            }
        }
        finally
        {
            await appending.CancelAsync();
        }

        Assert.That(await Task.WhenAll(readers), Is.All.GreaterThan(0));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Read_OfFeatureSettingsSeesOneWholeValueWhileTheFileIsReplacedOverAndOver(CancellationToken cancellationToken)
    {
        Theseus.Core.Features.FeatureSettings settings = new(_root);
        await settings.WriteAsync("sample", new SampleSettings { Number = 0, Padding = Padding(0) }, cancellationToken);
        using CancellationTokenSource writing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        Task<int>[] readers =
        [
            .. Enumerable.Range(0, Readers).Select(_ => Task.Run(() =>
            {
                int reads = 0;

                while (!writing.IsCancellationRequested)
                {
                    SampleSettings read = settings.Read<SampleSettings>("sample");

                    Assert.That(read.Padding, Is.EqualTo(Padding(read.Number)), "a read saw defaults or part of a value");
                    reads++;
                }

                return reads;
            })),
        ];

        try
        {
            for (int number = 1; number <= Writes; number++)
            {
                await settings.WriteAsync("sample", new SampleSettings { Number = number, Padding = Padding(number) },
                    cancellationToken);
            }
        }
        finally
        {
            await writing.CancelAsync();
        }

        Assert.That(await Task.WhenAll(readers), Is.All.GreaterThan(0));
    }

    private static CardLogEntry Entry(int number) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(number), "note", Padding(number), null, null);

    private static Sample Value(int number) => new(number, Padding(number));

    private static string Padding(int number) => new((char)('a' + (number % 26)), 2000 + number);

    private sealed record Sample(int Number, string Padding);

    private sealed class SampleSettings
    {
        public int Number { get; init; }

        public string Padding { get; init; } = string.Empty;
    }
}
