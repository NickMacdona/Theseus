using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class JsonLinesLogTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-lines-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "log.jsonl");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void Read_IsEmpty_BeforeTheFileExists()
    {
        Assert.That(new JsonLinesLog<Entry>(_path).Read(), Is.Empty);
    }

    [Test]
    public void Append_ThenRead_GivesTheRecordsInOrder()
    {
        JsonLinesLog<Entry> log = new(_path);

        log.Append(new Entry("a"));
        log.Append(new Entry("b"), new Entry("c"));

        Assert.That(log.Read().Select(entry => entry.Name), Is.EqualTo(new[] { "a", "b", "c" }));
    }

    [Test]
    public void ALineCutOffByACrash_IsEnded_SoTheNextRecordIsKept()
    {
        File.WriteAllText(_path, "{\"name\":\"a\"}\n{\"name\":\"cut");
        JsonLinesLog<Entry> log = new(_path);

        log.Append(new Entry("b"));

        Assert.That(log.Read().Select(entry => entry.Name), Is.EqualTo(new[] { "a", "b" }));
    }

    [Test]
    public void Append_WaitsForAWriterHoldingTheFileBriefly_AndLosesNoLine()
    {
        JsonLinesLog<Entry> log = new(_path);
        log.Append(new Entry("a"));

        using (FileStream held = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Task<bool> appending = Task.Run(() => log.Append(new Entry("b")));
            Thread.Sleep(80);
            held.Dispose();

            Assert.That(appending.Wait(TimeSpan.FromSeconds(5)) && appending.Result, Is.True);
        }

        Assert.That(log.Read().Select(entry => entry.Name), Is.EqualTo(new[] { "a", "b" }));
    }

    [Test]
    public void ManyThreads_Appending_LoseNoLine()
    {
        JsonLinesLog<Entry> log = new(_path);

        Parallel.For(0, 200, index => log.Append(new Entry(index.ToString(System.Globalization.CultureInfo.InvariantCulture))));

        Assert.That(log.Read(), Has.Count.EqualTo(200));
    }

    [Test]
    public void Read_GivesTheSameRecordsAgain_WhileTheFileIsUnchanged()
    {
        JsonLinesLog<Entry> log = new(_path);
        log.Append(new Entry("a"));

        IReadOnlyList<Entry> first = log.Read();

        Assert.That(log.Read(), Is.SameAs(first));
    }

    [Test]
    public void Read_SeesALineAnotherWriterAppended_AfterAnEarlierRead()
    {
        JsonLinesLog<Entry> log = new(_path);
        log.Append(new Entry("a"));
        _ = log.Read();

        new JsonLinesLog<Entry>(_path).Append(new Entry("b"));

        Assert.That(log.Read().Select(entry => entry.Name), Is.EqualTo(new[] { "a", "b" }));
    }

    public sealed record Entry(string Name);
}
