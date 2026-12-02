using System.Text.Json;
using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class AtomicFileTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-atomic-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "store.json");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void Read_SaysMissing_WhenThereIsNoFile()
    {
        Assert.That(new GuardedFile(_path, "the things", StoreFailureMode.ReadOnly).Read().Outcome, Is.EqualTo(FileReadOutcome.Missing));
    }

    [Test]
    public void Read_ReturnsTheText_WhenTheFileIsThere()
    {
        File.WriteAllText(_path, "[1]");

        FileReading reading = new GuardedFile(_path, "the things", StoreFailureMode.ReadOnly).Read();

        Assert.That((reading.Outcome, reading.Text), Is.EqualTo((FileReadOutcome.Read, "[1]")));
    }

    [Test]
    public void Read_SaysUnreadable_NotMissing_WhenAnotherProcessHoldsTheFileExclusively()
    {
        File.WriteAllText(_path, "[1]");
        using FileStream held = new(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        FileReading reading = new GuardedFile(_path, "the things", StoreFailureMode.ReadOnly).Read();

        Assert.That(reading.Outcome, Is.EqualTo(FileReadOutcome.Unreadable));
        Assert.That(reading.Problem, Is.Not.Empty);
    }

    [Test]
    public void WriteAllText_KeepsTheVersionItReplaced_AsTheBackup()
    {
        AtomicFile.WriteAllText(_path, "first");
        AtomicFile.WriteAllText(_path, "second");

        Assert.That((File.ReadAllText(_path), File.ReadAllText(_path + ".bak")), Is.EqualTo(("second", "first")));
    }

    [Test]
    public void WriteAllText_LeavesNoTemporaryFileBehind()
    {
        AtomicFile.WriteAllText(_path, "first");
        AtomicFile.WriteAllText(_path, "second");

        Assert.That(Directory.GetFiles(_directory, "*.tmp"), Is.Empty);
    }

    [Test]
    public void WriteAllText_Throws_AndLeavesTheFileAsItWas_WhenTheFileStaysLocked()
    {
        AtomicFile.WriteAllText(_path, "kept");
        using FileStream held = new(_path, FileMode.Open, FileAccess.Read, FileShare.Read);

        Assert.That(() => AtomicFile.WriteAllText(_path, "lost"), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        held.Dispose();
        Assert.That(File.ReadAllText(_path), Is.EqualTo("kept"));
        Assert.That(Directory.GetFiles(_directory, "*.tmp"), Is.Empty);
    }

    [Test]
    public void TwoThreadsWriting_AlwaysLeaveOneWholeVersion_AndNeitherFails()
    {
        string Version(int writer, int round) => JsonSerializer.Serialize(new { writer, round, padding = new string('x', 20_000) });

        List<Exception> failures = [];
        List<string> unreadable = [];
        bool writing = true;

        Thread reader = new(() =>
        {
            while (Volatile.Read(ref writing))
            {
                if (new GuardedFile(_path, "the things", StoreFailureMode.ReadOnly).Read() is { Outcome: FileReadOutcome.Read, Text: { } text })
                {
                    try
                    {
                        JsonDocument.Parse(text).Dispose();
                    }
                    catch (JsonException)
                    {
                        lock (unreadable)
                        {
                            unreadable.Add(text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
        });

        Thread[] writers = [.. Enumerable.Range(0, 2).Select(writer => new Thread(() =>
        {
            for (int round = 0; round < 100; round++)
            {
                try
                {
                    AtomicFile.WriteAllText(_path, Version(writer, round));
                }
                catch (Exception exception)
                {
                    lock (failures)
                    {
                        failures.Add(exception);
                    }
                }
            }
        }))];

        reader.Start();
        foreach (Thread writer in writers)
        {
            writer.Start();
        }

        foreach (Thread writer in writers)
        {
            writer.Join();
        }

        Volatile.Write(ref writing, false);
        reader.Join();

        Assert.Multiple(() =>
        {
            Assert.That(failures, Is.Empty);
            Assert.That(unreadable, Is.Empty, "a reader saw part of a version");
            Assert.That(() => JsonDocument.Parse(File.ReadAllText(_path)).Dispose(), Throws.Nothing);
            Assert.That(Directory.GetFiles(_directory, "*.tmp"), Is.Empty);
        });
    }
}
