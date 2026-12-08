using Theseus.Core.Cards;

namespace Theseus.Tests.Cards;

[TestFixture]
public class CardDataStoreTests
{
    private string _root = string.Empty;
    private CardDataStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-cards-{Guid.NewGuid():N}");
        _store = new CardDataStore(_root);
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
    public async Task WriteAsync_RoundTripsAValueThroughReadAsync()
    {
        Sample written = new("first", 3, [new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero)]);

        await _store.WriteAsync("card-one", "sample", written, CancellationToken.None);
        Sample? read = await _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None);

        Assert.That(read, Is.Not.Null);
        Assert.That(read!.Name, Is.EqualTo("first"));
        Assert.That(read.Count, Is.EqualTo(3));
        Assert.That(read.Moments, Is.EqualTo(written.Moments));
    }

    [Test]
    public async Task WriteAsync_PutsTheFileUnderTheCardsFolderWithASchemaVersion()
    {
        await _store.WriteAsync("card-one", "sample", new Sample("first", 1, []), CancellationToken.None);

        string text = await File.ReadAllTextAsync(Path.Combine(_root, "card-one", "sample.json"));

        Assert.That(text, Does.Contain("\"schemaVersion\": 1"));
    }

    [Test]
    public async Task WriteAsync_ReplacesWhatWasThere()
    {
        await _store.WriteAsync("card-one", "sample", new Sample("first", 1, []), CancellationToken.None);
        await _store.WriteAsync("card-one", "sample", new Sample("second", 2, []), CancellationToken.None);

        Sample? read = await _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None);

        Assert.That(read!.Name, Is.EqualTo("second"));
    }

    [Test]
    public async Task WriteAsync_LeavesNoFileWhenTheValueCannotBeSerialised()
    {
        Assert.ThrowsAsync<InvalidOperationException>(
            () => _store.WriteAsync("card-one", "sample", new Exploding(), CancellationToken.None));

        Assert.That(Directory.Exists(Path.Combine(_root, "card-one"))
                    ? Directory.GetFiles(Path.Combine(_root, "card-one"))
                    : [], Is.Empty);
        Assert.That(await _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task WriteAsync_KeepsTheOldFileWholeAndLeavesNoTemporaryWhenTheReplaceIsRefused()
    {
        await _store.WriteAsync("card-one", "sample", new Sample("first", 1, []), CancellationToken.None);
        string path = Path.Combine(_root, "card-one", "sample.json");

        await using (FileStream held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.That(
                async () => await _store.WriteAsync("card-one", "sample", new Sample("second", 2, []), CancellationToken.None),
                Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }

        Sample? read = await _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None);

        Assert.That(read!.Name, Is.EqualTo("first"));
        Assert.That(Directory.GetFiles(Path.Combine(_root, "card-one")).Select(Path.GetFileName),
            Is.EqualTo(new[] { "sample.json" }));
    }

    [Test]
    public async Task WriteAsync_KeepsOneWholeValueWhenManyWritersRace()
    {
        await Task.WhenAll(Enumerable.Range(0, 24).Select(index =>
            _store.WriteAsync("card-one", "sample", new Sample($"writer-{index}", index, []), CancellationToken.None)));

        Sample? read = await _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None);

        Assert.That(read!.Name, Is.EqualTo($"writer-{read.Count}"));
    }

    [Test]
    public async Task ReadAsync_ReturnsNothingForACardWithoutTheSection()
    {
        Assert.That(await _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None), Is.Null);
    }

    [Test]
    public void ReadAsync_ThrowsNamingTheFileWhenItIsNotJson()
    {
        string path = Seed("card-one", "sample", "{ not json");

        CardDataException thrown = Assert.ThrowsAsync<CardDataException>(
            () => _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None))!;

        Assert.That(thrown.Path, Is.EqualTo(path));
        Assert.That(thrown.Message, Does.Contain(path));
    }

    [Test]
    public void ReadAsync_ThrowsNamingTheFileWhenTheVersionIsNotThisOne()
    {
        string path = Seed("card-one", "sample", """{ "schemaVersion": 2, "value": { "name": "later", "count": 1, "moments": [] } }""");

        CardDataException thrown = Assert.ThrowsAsync<CardDataException>(
            () => _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None))!;

        Assert.That(thrown.Message, Does.Contain(path).And.Contain("schemaVersion 2"));
    }

    [Test]
    public void ReadAsync_ThrowsWhenTheVersionIsMissing()
    {
        Seed("card-one", "sample", """{ "value": { "name": "bare", "count": 1, "moments": [] } }""");

        Assert.ThrowsAsync<CardDataException>(
            () => _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None));
    }

    [Test]
    public void ReadAsync_ThrowsWhenTheValueIsTheWrongShape()
    {
        Seed("card-one", "sample", """{ "schemaVersion": 1, "value": { "count": "many" } }""");

        Assert.ThrowsAsync<CardDataException>(
            () => _store.ReadAsync<Sample>("card-one", "sample", CancellationToken.None));
    }

    [TestCase("..")]
    [TestCase(".")]
    [TestCase("")]
    [TestCase("  ")]
    [TestCase(@"..\elsewhere")]
    [TestCase("../elsewhere")]
    [TestCase(@"a\b")]
    [TestCase("a/b")]
    [TestCase(@"C:\elsewhere")]
    [TestCase("C:elsewhere")]
    [TestCase("trailing.")]
    [TestCase("trailing ")]
    [TestCase("star*")]
    public void WriteAsync_RefusesACardKeyThatIsNotAPlainName(string cardKey)
    {
        Assert.ThrowsAsync<ArgumentException>(
            () => _store.WriteAsync(cardKey, "sample", new Sample("x", 1, []), CancellationToken.None));

        Assert.That(Directory.Exists(_root), Is.False, "nothing may be created for a refused key");
    }

    [TestCase("..")]
    [TestCase(@"..\..\settings")]
    [TestCase("a/b")]
    [TestCase("")]
    public void ReadAsync_RefusesASectionThatIsNotAPlainName(string section)
    {
        Assert.ThrowsAsync<ArgumentException>(
            () => _store.ReadAsync<Sample>("card-one", section, CancellationToken.None));
    }

    [Test]
    public void CardsWithAsync_RefusesASectionThatIsNotAPlainName()
    {
        Assert.ThrowsAsync<ArgumentException>(() => _store.CardsWithAsync(@"..\x", CancellationToken.None));
    }

    [Test]
    public async Task CardsWithAsync_ListsOnlyTheCardsHoldingTheSection()
    {
        await _store.WriteAsync("card-two", "sample", new Sample("b", 2, []), CancellationToken.None);
        await _store.WriteAsync("card-one", "sample", new Sample("a", 1, []), CancellationToken.None);
        await _store.WriteAsync("card-three", "other", new Sample("c", 3, []), CancellationToken.None);

        IReadOnlyList<string> cards = await _store.CardsWithAsync("sample", CancellationToken.None);

        Assert.That(cards, Is.EqualTo(new[] { "card-one", "card-two" }));
    }

    [Test]
    public async Task CardsWithAsync_IsEmptyBeforeAnythingIsWritten()
    {
        Assert.That(await _store.CardsWithAsync("sample", CancellationToken.None), Is.Empty);
    }

    [Test]
    public void Constructor_RefusesARootThatIsNotAFullPath()
    {
        Assert.Throws<ArgumentException>(() => _ = new CardDataStore("cards"));
    }

    private string Seed(string cardKey, string section, string text)
    {
        string folder = Path.Combine(_root, cardKey);
        string path = Path.Combine(folder, section + ".json");

        Directory.CreateDirectory(folder);
        File.WriteAllText(path, text);

        return path;
    }

    private sealed record Sample(string Name, int Count, IReadOnlyList<DateTimeOffset> Moments);

    private sealed class Exploding
    {
        public string Name => throw new InvalidOperationException("this value cannot be read");
    }
}
