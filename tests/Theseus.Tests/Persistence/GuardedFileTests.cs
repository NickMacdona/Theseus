using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class GuardedFileTests
{
    private const string Bad = "{ this is not a list";

    private string _directory = string.Empty;
    private string _path = string.Empty;
    private StoreHealth _health = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-guarded-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "store.json");
        _health = new StoreHealth();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void AMissingFile_OpensAsNothing_AndCanBeWritten()
    {
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);

        Assert.That(file.Open(Parse), Is.Null);
        Assert.That(file.IsUnreadable, Is.False);
        Assert.That(file.Write("[1]"), Is.True);
    }

    [Test]
    public void AFileThatDoesNotParse_IsUnreadable_KeptAside_AndReportedToTheBoard()
    {
        File.WriteAllText(_path, Bad);
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);

        file.Open(Parse);

        Assert.Multiple(() =>
        {
            Assert.That(file.IsUnreadable, Is.True);
            Assert.That(File.ReadAllText(file.KeptAside!), Is.EqualTo(Bad));
            Assert.That(_health.Problems.Single().Kind, Is.EqualTo(StoreProblemKind.Unreadable));
            Assert.That(_health.Problems.Single().Detail, Does.StartWith("The things could not be read"));
        });
    }

    [Test]
    public void AnEmptyFile_IsUnreadable_NotMissing()
    {
        File.WriteAllText(_path, string.Empty);
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);

        file.Open(Parse);

        Assert.That(file.IsUnreadable, Is.True);
    }

    [Test]
    public void AReadOnlyStore_RefusesToSaveOverItsUnreadableFile()
    {
        File.WriteAllText(_path, Bad);
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);
        file.Open(Parse);

        Assert.That(file.Write("[]"), Is.False);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(Bad));
    }

    [Test]
    public void AFailClosedStore_GoesOnSaving()
    {
        File.WriteAllText(_path, Bad);
        GuardedFile file = Guarded(StoreFailureMode.FailClosed);
        file.Open(Parse);

        Assert.That(file.Write("[1]"), Is.True);
        Assert.That(File.ReadAllText(file.KeptAside!), Is.EqualTo(Bad));
    }

    [Test]
    public void AFailedSave_IsReportedToTheCallerAndTheBoard_AndClearedByTheNextThatSucceeds()
    {
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);
        file.Write("[1]");

        bool saved;
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            saved = file.Write("[2]");
        }

        Assert.That(saved, Is.False);
        Assert.That(_health.Problems.Single().Kind, Is.EqualTo(StoreProblemKind.WriteFailed));
        Assert.That(file.Write("[3]"), Is.True);
        Assert.That(_health.Problems, Is.Empty);
    }

    [Test]
    public void RestoreBackup_PutsTheLastGoodVersionBack_AndKeepsTheBadOne()
    {
        GuardedFile writer = Guarded(StoreFailureMode.ReadOnly);
        writer.Write("[1]");
        writer.Write("[2]");
        File.WriteAllText(_path, Bad);
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);
        file.Open(Parse);

        Assert.That(file.HasUsableBackup, Is.True);
        Assert.That(file.RestoreBackup(), Is.Null);
        Assert.That(File.ReadAllText(_path), Is.EqualTo("[1]"));
        Assert.That(File.ReadAllText(file.KeptAside!), Is.EqualTo(Bad));
    }

    [Test]
    public void RestoreBackup_IsNotOffered_WhenTheBackupDoesNotParseEither()
    {
        File.WriteAllText(AtomicFile.BackupOf(_path), Bad);
        File.WriteAllText(_path, Bad);
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);
        file.Open(Parse);

        Assert.That(file.HasUsableBackup, Is.False);
        Assert.That(file.RestoreBackup(), Is.Not.Null);
    }

    [Test]
    public void StartEmpty_MovesTheBadFileAside_SoTheNextStartFindsNoFile()
    {
        File.WriteAllText(_path, Bad);
        GuardedFile file = Guarded(StoreFailureMode.ReadOnly);
        file.Open(Parse);

        Assert.That(file.StartEmpty(), Is.Null);
        Assert.That(File.Exists(_path), Is.False);
        Assert.That(Directory.GetFiles(_directory, "store.json.set-aside-*").Select(File.ReadAllText), Is.EqualTo(new[] { Bad }));
        Assert.That(Guarded(StoreFailureMode.ReadOnly).Open(Parse), Is.Null);
    }

    private GuardedFile Guarded(StoreFailureMode mode) => new(_path, "the things", mode, _health);

    private static List<int>? Parse(string text) => JsonSerializer.Deserialize<List<int>>(text);
}
