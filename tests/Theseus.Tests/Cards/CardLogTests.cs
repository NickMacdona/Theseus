using Theseus.Core.Cards;

namespace Theseus.Tests.Cards;

[TestFixture]
public class CardLogTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private CardLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-cardlog-{Guid.NewGuid():N}");
        _log = new CardLog(_root);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task AppendAsync_RoundTripsEntriesOldestFirst()
    {
        CardLogEntry first = new(Noon, "note", "first", "card-two", "ref-1");
        CardLogEntry second = new(Noon.AddMinutes(1), "note", "second\nline", null, null);

        await _log.AppendAsync("card-one", first, CancellationToken.None);
        await _log.AppendAsync("card-one", second, CancellationToken.None);

        Assert.That(await All("card-one"), Is.EqualTo(new[] { first, second }));
    }

    [Test]
    public async Task AppendAsync_WritesOneLinePerEntryInTheCardsFolder()
    {
        await _log.AppendAsync("card-one", new CardLogEntry(Noon, "note", "a\nb", null, null), CancellationToken.None);
        await _log.AppendAsync("card-one", new CardLogEntry(Noon, "note", "c", null, null), CancellationToken.None);

        string[] lines = await File.ReadAllLinesAsync(Path.Combine(_root, "card-one", "log.jsonl"));

        Assert.That(lines, Has.Length.EqualTo(2));
    }

    [Test]
    public async Task AppendAsync_KeepsEveryEntryWholeWhenManyAppendAtOnce()
    {
        CardLog other = new(_root);

        await Task.WhenAll(Enumerable.Range(0, 200).Select(index => Task.Run(() =>
            (index % 2 == 0 ? _log : other).AppendAsync("card-one",
                new CardLogEntry(Noon.AddSeconds(index), "note", new string('x', 500) + index, null, null),
                CancellationToken.None))));

        List<CardLogEntry> entries = await All("card-one");

        Assert.That(entries, Has.Count.EqualTo(200));
        Assert.That(entries.Select(entry => entry.AtUtc).Distinct().Count(), Is.EqualTo(200));
    }

    [Test]
    public async Task ReadAsync_IsEmptyForACardWithNoLog()
    {
        Assert.That(await All("card-one"), Is.Empty);
    }

    [Test]
    public async Task ReadAsync_KeepsCardsApart()
    {
        await _log.AppendAsync("card-one", new CardLogEntry(Noon, "note", "one", null, null), CancellationToken.None);
        await _log.AppendAsync("card-two", new CardLogEntry(Noon, "note", "two", null, null), CancellationToken.None);

        Assert.That((await All("card-two")).Select(entry => entry.Text), Is.EqualTo(new[] { "two" }));
    }

    [Test]
    public async Task ReadAsync_ThrowsNamingTheFileAndLineWhenALineIsNotAnEntry()
    {
        await _log.AppendAsync("card-one", new CardLogEntry(Noon, "note", "good", null, null), CancellationToken.None);
        string path = Path.Combine(_root, "card-one", "log.jsonl");
        await File.AppendAllTextAsync(path, "{ torn\n");

        CardDataException thrown = Assert.ThrowsAsync<CardDataException>(() => All("card-one"))!;

        Assert.That(thrown.Message, Does.Contain(path).And.Contain("Line 2"));
    }

    [TestCase("..")]
    [TestCase(@"..\elsewhere")]
    [TestCase("a/b")]
    [TestCase("")]
    public void AppendAsync_RefusesACardKeyThatIsNotAPlainName(string cardKey)
    {
        Assert.ThrowsAsync<ArgumentException>(() =>
            _log.AppendAsync(cardKey, new CardLogEntry(Noon, "note", "x", null, null), CancellationToken.None));
    }

    [Test]
    public void ReadAsync_RefusesACardKeyThatIsNotAPlainName()
    {
        Assert.ThrowsAsync<ArgumentException>(() => All(@"..\elsewhere"));
    }

    private async Task<List<CardLogEntry>> All(string cardKey)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(cardKey, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }
}
