using Theseus.Core.Settings;

namespace Theseus.Tests.Pack;

[TestFixture]
public class PackDirectorySettingTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;
    private SettingsStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-packsetting-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "settings.json");
        _store = new SettingsStore(_path, Path.Combine(_directory, "workstreams"));
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void Default_HasNoPack()
    {
        Assert.That(TheseusSettings.Default.PackDirectory, Is.Empty);
    }

    [Test]
    public void Read_HasNoPackOnAFirstRun()
    {
        Assert.That(_store.Read().PackDirectory, Is.Empty);
    }

    [Test]
    public void Write_RemembersThePackDirectory()
    {
        _store.Write(TheseusSettings.Default with { PackDirectory = @"D:\packs\synthetic" });

        Assert.That(_store.Read().PackDirectory, Is.EqualTo(@"D:\packs\synthetic"));
    }

    [Test]
    public void Read_HasNoPackOnAFileWrittenBeforeTheSettingExisted()
    {
        File.WriteAllText(_path, """{ "planDirectory": "C:\\work\\plans", "terminalWindowName": "theseus" }""");

        Assert.That(_store.Read().PackDirectory, Is.Empty);
    }

    [Test]
    public void Read_TreatsAnExplicitNullAsNoPack()
    {
        File.WriteAllText(_path, """{ "planDirectory": "C:\\work\\plans", "packDirectory": null }""");

        Assert.That(_store.Read().PackDirectory, Is.Empty);
    }

    [Test]
    public void Read_TrimsSurroundingWhitespace()
    {
        File.WriteAllText(_path, """{ "planDirectory": "C:\\work\\plans", "packDirectory": "  D:\\packs\\p  " }""");

        Assert.That(_store.Read().PackDirectory, Is.EqualTo(@"D:\packs\p"));
    }
}
