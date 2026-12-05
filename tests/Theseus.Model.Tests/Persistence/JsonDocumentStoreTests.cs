using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class JsonDocumentStoreTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-document-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "document.json");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void Load_IsNull_BeforeTheFileExists()
    {
        Assert.That(Store().Load(), Is.Null);
    }

    [Test]
    public void Save_ThenLoad_RoundTripsTheDocument()
    {
        JsonDocumentStore<Note> store = Store();

        Assert.That(store.Save(new Note("one", 1)), Is.True);

        Assert.That(Store().Load(), Is.EqualTo(new Note("one", 1)));
    }

    [Test]
    public void Load_ReadsTheFileOnce_SoMemoryIsAuthoritative()
    {
        JsonDocumentStore<Note> store = Store();
        store.Save(new Note("mine", 1));
        File.WriteAllText(_path, "{ \"text\": \"someone else's\", \"count\": 2 }");

        Assert.That(store.Load(), Is.EqualTo(new Note("mine", 1)));
    }

    [Test]
    public void Load_GivesEachCallerItsOwnCopy()
    {
        JsonDocumentStore<List<string>> store = new(_path, "the list", StoreFailureMode.ReadOnly);
        store.Save(["a"]);

        store.Load()!.Add("changed by one caller");

        Assert.That(store.Load(), Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void AnUnreadableFile_LoadsAsNothing_AndIsNotSavedOver()
    {
        File.WriteAllText(_path, "{ cut off");
        JsonDocumentStore<Note> store = Store();

        Assert.That(store.Load(), Is.Null);
        Assert.That(store.IsUnreadable, Is.True);
        Assert.That(store.Save(new Note("over it", 1)), Is.False);
        Assert.That(File.ReadAllText(_path), Is.EqualTo("{ cut off"));
    }

    [Test]
    public void ADeferredSave_ReachesTheFile_WhenFlushed()
    {
        JsonDocumentStore<Note> store = Store(Durability.Deferred);

        store.Save(new Note("later", 1));
        Assert.That(store.Load(), Is.EqualTo(new Note("later", 1)), "what is waiting is what is read");
        store.Flush();

        Assert.That(Store().Load(), Is.EqualTo(new Note("later", 1)));
    }

    [Test]
    public void DeferredSaves_InABurst_AreWrittenOnce_WithTheLast()
    {
        JsonDocumentStore<Note> store = Store(Durability.Deferred);

        store.Save(new Note("first", 1));
        store.Save(new Note("last", 2));
        store.Flush();

        Assert.That(Store().Load(), Is.EqualTo(new Note("last", 2)));
        Assert.That(File.Exists(_path + ".bak"), Is.False, "one write replaces nothing, so leaves no backup");
    }

    [Test]
    public void ADeferredSave_IsWrittenOnItsOwn_AfterHalfASecond()
    {
        JsonDocumentStore<Note> store = Store(Durability.Deferred);

        store.Save(new Note("soon", 1));

        Assert.That(() => File.Exists(_path), Is.True.After(3000, 50));
    }

    private JsonDocumentStore<Note> Store(Durability durability = Durability.Durable) =>
        new(_path, "the note", StoreFailureMode.ReadOnly, durability: durability);

    public sealed record Note(string Text, int Count);
}
