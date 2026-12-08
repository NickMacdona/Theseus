using Theseus.Core.Cards;

namespace Theseus.Tests.Cards;

[TestFixture]
public class CardFoldersTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp() => _root = Path.Combine(Path.GetTempPath(), $"theseus-cardfolders-{Guid.NewGuid():N}");

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task RemoveAsync_TakesTheCardsSectionsAndLogWithIt()
    {
        CardDataStore store = new(_root);
        CardLog log = new(_root);
        await store.WriteAsync("card-one", "sample", "kept?", CancellationToken.None);
        await log.AppendAsync("card-one", new CardLogEntry(DateTimeOffset.UnixEpoch, "note", "x", null, null),
            CancellationToken.None);

        await new CardFolders(_root).RemoveAsync("card-one", CancellationToken.None);

        Assert.That(Directory.Exists(Path.Combine(_root, "card-one")), Is.False);
        Assert.That(await store.ReadAsync<string>("card-one", "sample", CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task RemoveAsync_LeavesOtherCardsAlone()
    {
        CardDataStore store = new(_root);
        await store.WriteAsync("card-one", "sample", "one", CancellationToken.None);
        await store.WriteAsync("card-two", "sample", "two", CancellationToken.None);

        await new CardFolders(_root).RemoveAsync("card-one", CancellationToken.None);

        Assert.That(await store.ReadAsync<string>("card-two", "sample", CancellationToken.None), Is.EqualTo("two"));
    }

    [Test]
    public void RemoveAsync_IsQuietForACardWithNoFolder()
    {
        Assert.DoesNotThrowAsync(() => new CardFolders(_root).RemoveAsync("card-one", CancellationToken.None));
    }

    [TestCase("..")]
    [TestCase(".")]
    [TestCase(@"..\elsewhere")]
    [TestCase("")]
    public void RemoveAsync_RefusesACardKeyThatIsNotAPlainName(string cardKey)
    {
        Directory.CreateDirectory(_root);

        Assert.Throws<ArgumentException>(() => _ = new CardFolders(_root).RemoveAsync(cardKey, CancellationToken.None));
        Assert.That(Directory.Exists(_root), Is.True);
    }
}
