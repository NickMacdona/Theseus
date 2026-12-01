using Theseus.Core.Domain;
using Theseus.Core.Duties;
using Theseus.Core.Links;
using Theseus.Core.Persistence;
using Theseus.Core.Proposals;
using Theseus.Core.Settings;
using Theseus.Tests.Duties;

namespace Theseus.Tests.Persistence;

/// <summary>
/// For every store: a file that is there but cannot be read is never saved over by the next ordinary change, and a copy of
/// it is kept aside. These are the acceptance tests the stores' later repositories must still pass.
/// </summary>
[TestFixture]
public class CorruptThenSaveTests
{
    private const string Bad = "{ \"half\": [ a file cut off part way";
    private static readonly DateTimeOffset Nine = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _directory = string.Empty;
    private StoreHealth _health = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-corrupt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _health = new StoreHealth();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void TheBoard_IsNotSavedOver()
    {
        string path = Corrupt("board.json");
        BoardStore store = new(path, _health);

        Assert.That(store.Read(), Is.Empty);
        store.Write([new WorkstreamSidecar("card", "Today", false, false, false, false, [], null, null, Nine, Nine)]);

        AssertKept(path, store.File);
    }

    [Test]
    public void ThePreferences_UseTheDefaults_AndAreNotSavedOver()
    {
        string path = Corrupt("settings.json");
        SettingsStore store = new(path, _health);

        Assert.That(store.Read(), Is.EqualTo(TheseusSettings.Default));
        store.Write(TheseusSettings.Default with { JiraBaseUrl = "https://example.test" });

        AssertKept(path, store.File);
    }

    [Test]
    public void TheWorkItems_AreNotSavedOver()
    {
        string path = Corrupt("work-items.json");
        WorkItemBook book = new(path, _health);

        book.Record(new WorkItem("card", WorkItemKind.Jira, "ABC-1", "A title", null, Nine));

        AssertKept(path, book.File);
    }

    [Test]
    public void TheLinks_AreNotSavedOver()
    {
        string path = Corrupt("links.json");
        LinkStateStore store = new(path, _health);
        LinkBook book = new(store, new DutyTestClock(Nine));

        Assert.That(book.All, Is.Empty);
        book.Add(LinkKind.HandsOver, "a", "b", output: @"C:\work\REPORT.md");

        AssertKept(path, store.File);
    }

    [Test]
    public void TheProposals_AreNotSavedOver()
    {
        string path = Corrupt("proposals.json");
        ProposalStateStore store = new(path, _health);
        ProposalBook book = new(store, new DutyTestClock(Nine));

        book.Propose("lead", "s1", new ProposalRequest("A spike", @"C:\work\BRIEF.md", true, null, "A verdict.", [], null),
            new ProposalCheckResult(null, []));

        AssertKept(path, store.File);
    }

    [Test]
    public void TheDuties_AreNotSavedOver()
    {
        string path = Corrupt("duties.json");
        DutyStore store = new(path, _health);
        DutyBook book = new(store, new DutyTestClock(Nine), TimeZoneInfo.Utc);

        Assert.That(book.All, Is.Empty);
        book.Set("card", "Check", "do the check", DutyCadence.Every(TimeSpan.FromMinutes(20)), DutyEnd.Never, null);

        AssertKept(path, store.File);
    }

    private string Corrupt(string name)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, Bad);

        return path;
    }

    private void AssertKept(string path, GuardedFile file) =>
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(path), Is.EqualTo(Bad), "the unreadable file was saved over");
            Assert.That(file.KeptAside is { } aside && File.ReadAllText(aside) == Bad, Is.True, "no copy was kept aside");
            Assert.That(_health.Problems.Select(problem => problem.Kind), Is.EqualTo(new[] { StoreProblemKind.Unreadable }),
                "the board was not told");
        });
}
