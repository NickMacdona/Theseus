using Theseus.Core.Abstractions;
using Theseus.Core.Features;

namespace Theseus.Tests.Features;

[TestFixture]
public class FeatureSettingsTests
{
    private string _directory = string.Empty;
    private FeatureSettings _settings = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-features-{Guid.NewGuid():N}");
        _settings = new FeatureSettings(_directory);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void Read_ReturnsDefaultsWhenTheFeatureHasNoFile()
    {
        SampleSettings read = _settings.Read<SampleSettings>("sample");

        Assert.That(read.Folder, Is.EqualTo("default-folder"));
        Assert.That(read.QuietSeconds, Is.EqualTo(20));
        Assert.That(Directory.Exists(_directory), Is.False, "reading defaults creates nothing");
    }

    [Test]
    public async Task WriteAsync_RoundTripsThroughRead()
    {
        await _settings.WriteAsync("sample",
            new SampleSettings { Folder = "elsewhere", QuietSeconds = 45, Poll = new SamplePoll { Seconds = 7 } },
            CancellationToken.None);

        SampleSettings read = _settings.Read<SampleSettings>("sample");

        Assert.That(read.Folder, Is.EqualTo("elsewhere"));
        Assert.That(read.QuietSeconds, Is.EqualTo(45));
        Assert.That(read.Poll.Seconds, Is.EqualTo(7));
    }

    [Test]
    public async Task WriteAsync_PutsTheFileWherePathForSaysAndLeavesNoTemporary()
    {
        await _settings.WriteAsync("sample", new SampleSettings(), CancellationToken.None);

        Assert.That(_settings.PathFor("sample"), Is.EqualTo(Path.Combine(_directory, "sample.json")));
        Assert.That(Directory.GetFiles(_directory).Select(Path.GetFileName), Is.EqualTo(new[] { "sample.json" }));
    }

    [Test]
    public async Task WriteAsync_KeepsTheOldFileWholeWhenTheReplaceIsRefused()
    {
        await _settings.WriteAsync("sample", new SampleSettings { Folder = "first" }, CancellationToken.None);

        await using (FileStream held = new(_settings.PathFor("sample"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.That(
                async () => await _settings.WriteAsync("sample", new SampleSettings { Folder = "second" }, CancellationToken.None),
                Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }

        Assert.That(_settings.Read<SampleSettings>("sample").Folder, Is.EqualTo("first"));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
    }

    [Test]
    public void Read_FillsOnlyWhatTheFileGivesAndKeepsTheOtherDefaults()
    {
        Seed("sample", """{ "quietSeconds": 5 }""");

        SampleSettings read = _settings.Read<SampleSettings>("sample");

        Assert.That(read.QuietSeconds, Is.EqualTo(5));
        Assert.That(read.Folder, Is.EqualTo("default-folder"));
    }

    [Test]
    public void Read_ThrowsNamingTheFileAndThePropertyTheRecordDoesNotHave()
    {
        string path = Seed("sample", """{ "folder": "x", "quietSecond": 5 }""");

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => _settings.Read<SampleSettings>("sample"))!;

        Assert.That(thrown.Path, Is.EqualTo(path));
        Assert.That(thrown.Message, Does.Contain(path).And.Contain("quietSecond"));
    }

    [Test]
    public void Read_ThrowsNamingAnUnknownPropertyInsideANestedObject()
    {
        Seed("sample", """{ "poll": { "second": 5 } }""");

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => _settings.Read<SampleSettings>("sample"))!;

        Assert.That(thrown.Message, Does.Contain("second"));
    }

    [Test]
    public void Read_ThrowsNamingTheFileWhenItIsNotJson()
    {
        string path = Seed("sample", "{ not json");

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => _settings.Read<SampleSettings>("sample"))!;

        Assert.That(thrown.Message, Does.Contain(path));
    }

    [Test]
    public void Read_ThrowsNamingTheFileWhenAValueIsTheWrongType()
    {
        string path = Seed("sample", """{ "quietSeconds": "soon" }""");

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => _settings.Read<SampleSettings>("sample"))!;

        Assert.That(thrown.Message, Does.Contain(path).And.Contain("quietSeconds"));
    }

    [Test]
    public void Read_ThrowsWhenTheFileHoldsNull()
    {
        Seed("sample", "null");

        Assert.Throws<FeatureSettingsException>(() => _settings.Read<SampleSettings>("sample"));
    }

    [TestCase("..")]
    [TestCase(".")]
    [TestCase("")]
    [TestCase(@"..\settings")]
    [TestCase("../settings")]
    [TestCase(@"a\b")]
    [TestCase("a/b")]
    [TestCase(@"C:\elsewhere")]
    [TestCase("trailing.")]
    public void Read_RefusesAFeatureNameThatIsNotAPlainName(string feature)
    {
        Assert.Throws<ArgumentException>(() => _settings.Read<SampleSettings>(feature));
        Assert.Throws<ArgumentException>(() => _settings.PathFor(feature));
    }

    [TestCase("..")]
    [TestCase(@"..\settings")]
    [TestCase("a/b")]
    public void WriteAsync_RefusesAFeatureNameThatIsNotAPlainNameAndWritesNothing(string feature)
    {
        Assert.ThrowsAsync<ArgumentException>(
            () => _settings.WriteAsync(feature, new SampleSettings(), CancellationToken.None));

        Assert.That(Directory.Exists(_directory), Is.False);
    }

    [Test]
    public void Constructor_RefusesADirectoryThatIsNotAFullPath()
    {
        Assert.Throws<ArgumentException>(() => _ = new FeatureSettings("features"));
    }

    [Test]
    public void FeaturesDirectory_IsUnderTheDataFolder()
    {
        TheseusPaths paths = new(Path.Combine(_directory, "data"), Path.Combine(_directory, "claude"));

        Assert.That(paths.FeaturesDirectory, Is.EqualTo(Path.Combine(_directory, "data", "features")));
    }

    private string Seed(string feature, string text)
    {
        string path = Path.Combine(_directory, feature + ".json");

        Directory.CreateDirectory(_directory);
        File.WriteAllText(path, text);

        return path;
    }

    private sealed class SampleSettings
    {
        public string Folder { get; set; } = "default-folder";

        public int QuietSeconds { get; set; } = 20;

        public SamplePoll Poll { get; set; } = new();
    }

    private sealed class SamplePoll
    {
        public int Seconds { get; set; } = 15;
    }
}
