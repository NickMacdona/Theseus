using Theseus.Model.Settings;

namespace Theseus.Tests.Settings;

[TestFixture]
public class SettingsDocumentTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-settings-document-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "settings.json");
        new SettingsStore(_path).Write(TheseusSettings.Default with { JiraBaseUrl = "https://example.test" });
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void TheFile_IsParsedOnce_HoweverOftenItIsRead()
    {
        SettingsDocument document = new(_path);
        SettingsStore store = new(document);
        SettingsSlice<string> slice = new(document, settings => settings.JiraBaseUrl, (settings, url) => settings with { JiraBaseUrl = url });

        for (int pass = 0; pass < 100; pass++)
        {
            _ = store.Read();
            _ = slice.Value;
        }

        Assert.That(document.Parses, Is.EqualTo(1));
    }

    [Test]
    public void AFieldClearedByAnUpdate_ReadsAsItsDefault_AtOnce()
    {
        SettingsDocument document = new(_path);

        document.Update(settings => settings with { TerminalWindowName = "" });

        Assert.That(document.Current.TerminalWindowName, Is.EqualTo(TheseusSettings.Default.TerminalWindowName));
    }

    [Test]
    public void TwentyThreads_Updating_LoseNoChange()
    {
        SettingsDocument document = new(_path);

        Parallel.For(0, 20, index => document.Update(settings => settings with
        {
            CardsStoppedByOwner = [.. settings.CardsStoppedByOwner, $"card-{index}"],
        }));

        Assert.That(document.Current.CardsStoppedByOwner, Has.Count.EqualTo(20));
        Assert.That(new SettingsDocument(_path).Current.CardsStoppedByOwner, Has.Count.EqualTo(20), "every change reached the file");
    }

    [Test]
    public void ASlice_ChangesOnlyItsPart()
    {
        SettingsDocument document = new(_path);
        SettingsSlice<IReadOnlyList<string>> stopped = new(document, settings => settings.CardsStoppedByOwner,
            (settings, cards) => settings with { CardsStoppedByOwner = cards });
        SettingsSlice<string> jira = new(document, settings => settings.JiraBaseUrl, (settings, url) => settings with { JiraBaseUrl = url });

        jira.Update(_ => "https://changed.test");
        stopped.Update(cards => [.. cards, "git-1"]);

        TheseusSettings read = new SettingsStore(_path).Read();
        Assert.That(read.JiraBaseUrl, Is.EqualTo("https://changed.test"));
        Assert.That(read.CardsStoppedByOwner, Is.EqualTo(new[] { "git-1" }));
    }

    [Test]
    public void TheFacade_AndASlice_SeeEachOthersChanges()
    {
        SettingsDocument document = new(_path);
        SettingsStore store = new(document);
        SettingsSlice<string> jira = new(document, settings => settings.JiraBaseUrl, (settings, url) => settings with { JiraBaseUrl = url });

        store.Write(store.Read() with { JiraBaseUrl = "https://facade.test" });

        Assert.That(jira.Value, Is.EqualTo("https://facade.test"));
    }

    [Test]
    public void Changed_IsRaised_AfterAnUpdate()
    {
        SettingsDocument document = new(_path);
        int raised = 0;
        document.Changed += (_, _) => raised++;

        document.Update(settings => settings with { ShowArchived = true });

        Assert.That(raised, Is.EqualTo(1));
    }
}
