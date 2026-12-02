using Theseus.Model.Domain;
using Theseus.Model.Duties;
using Theseus.Model.Links;
using Theseus.Model.Locks;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Proposals;
using Theseus.Model.Settings;
using Theseus.Model.Waits;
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

        AssertKept(path);
    }

    [Test]
    public void ThePreferences_UseTheDefaults_AndAreNotSavedOver()
    {
        string path = Corrupt("settings.json");
        SettingsStore store = new(path, _health);

        Assert.That(store.Read(), Is.EqualTo(TheseusSettings.Default));
        store.Write(TheseusSettings.Default with { JiraBaseUrl = "https://example.test" });

        AssertKept(path);
    }

    [Test]
    public void TheWorkItems_AreNotSavedOver()
    {
        string path = Corrupt("work-items.json");
        WorkItemBook book = new(path, _health);

        book.Record(new WorkItem("card", WorkItemKind.Jira, "ABC-1", "A title", null, Nine));

        AssertKept(path);
    }

    [Test]
    public void TheLinks_AreNotSavedOver()
    {
        string path = Corrupt("links.json");
        LinkStateStore store = new(path, _health);
        LinkBook book = new(store, new DutyTestClock(Nine));

        Assert.That(book.All, Is.Empty);
        book.Add(LinkKind.HandsOver, "a", "b", output: @"C:\work\REPORT.md");

        AssertKept(path);
    }

    [Test]
    public void TheProposals_AreNotSavedOver()
    {
        string path = Corrupt("proposals.json");
        ProposalStateStore store = new(path, _health);
        ProposalBook book = new(store, new DutyTestClock(Nine));

        book.Propose("lead", "s1", new ProposalRequest("A spike", @"C:\work\BRIEF.md", true, null, "A verdict.", [], null),
            new ProposalCheckResult(null, []));

        AssertKept(path);
    }

    [Test]
    public void TheDuties_AreNotSavedOver()
    {
        string path = Corrupt("duties.json");
        DutyStore store = new(path, _health);
        DutyBook book = new(store, new DutyTestClock(Nine), TimeZoneInfo.Utc);

        Assert.That(book.All, Is.Empty);
        book.Set("card", "Check", "do the check", DutyCadence.Every(TimeSpan.FromMinutes(20)), DutyEnd.Never, null);

        AssertKept(path);
    }

    [Test]
    public void TheLockResourceTable_IsNotSavedOver()
    {
        string path = Corrupt("resources.json");
        ResourceTableStore store = new(path, _health);

        Assert.That(store.Load().Rules.Select(rule => rule.Name), Is.EqualTo(ResourceTable.SeedRules.Select(rule => rule.Name)));
        store.Save(ResourceTable.Seeded());

        AssertKept(path);
    }

    [Test]
    public void TheRememberedProjectMembers_AreNotSavedOver()
    {
        string path = Corrupt("project-members.json");
        RememberedProjects store = new(path, _health);

        store.Load();
        store.Remember(ProjectMembers.None);

        AssertKept(path);
    }

    [Test]
    public void TheReportedAcceptances_AreNotSavedOver()
    {
        string path = Corrupt("reported-acceptances.json");
        ReportedAcceptanceStore store = new(path, _health);

        store.Report(new ReportedAcceptance("p", "slug", "hash", "card", "Card", "yes", Nine));

        AssertKept(path);
    }

    [Test]
    public void TheSpecAcceptances_AreNotSavedOver_AndTheAcceptanceIsRefused()
    {
        string path = Corrupt("spec-acceptances.json");
        SpecAcceptanceStore store = new(path, _health);

        Assert.That(() => store.Accept(new SpecAcceptance("p", "slug", "hash", Nine)), Throws.InstanceOf<IOException>());

        AssertKept(path);
    }

    [Test]
    public void TheStartRequests_AreNotSavedOver()
    {
        string path = Corrupt("start-requests.json");
        StartRequestStore store = new(path, _health);

        store.Load();
        store.Save([new StartRequest("r1", "card", "lead", null, null, Nine)]);

        AssertKept(path);
    }

    [Test]
    public void TheStageSkips_AreNotSavedOver()
    {
        string path = Corrupt("stage-skips.json");
        StageReportBook book = new(path, _health);

        book.Skip("p", "slug", PipelineStage.Research, "known already", Nine);

        AssertKept(path);
    }

    [Test]
    public void ThePausesLeft_AreNotSavedOver()
    {
        string path = Corrupt("left-paused.json");
        LeftPaused store = new(path, _health);

        store.Leave("card", Nine);

        AssertKept(path);
    }

    [Test]
    public void TheReportsOpened_AreNotSavedOver()
    {
        string path = Corrupt("reports-opened.json");
        ReportsOpened store = new(path, _health);

        store.Open("lk-1", Nine);

        AssertKept(path);
    }

    private string Corrupt(string name)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, Bad);

        return path;
    }

    private void AssertKept(string path) =>
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(path), Is.EqualTo(Bad), "the unreadable file was saved over");
            Assert.That(Directory.GetFiles(_directory, Path.GetFileName(path) + ".unreadable-*").Select(File.ReadAllText),
                Is.EqualTo(new[] { Bad }), "no copy was kept aside");
            Assert.That(_health.Problems.Select(problem => problem.Kind), Is.EqualTo(new[] { StoreProblemKind.Unreadable }),
                "the board was not told");
        });
}
