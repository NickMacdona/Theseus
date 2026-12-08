using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>An overview report is assembled from a project's file, its records and the board, and written to its home.</summary>
[TestFixture]
public class OverviewReportTests
{
    private const string Body =
        "Intro prose about the project.\n\n## Objective\n\nGrow the widget.\n\n## Acceptance criteria\n\n- [ ] It grows.\n\n"
        + "## Repos\n\n| Repo | Role |\n|---|---|\n| widget-repo | code |\n\n"
        + "## Phase 1: First (Under way)\n\n**Exit gate:** the user accepts it.\n\n### Objective 1.1: Build it (Under way)\n\n"
        + "- [x] Part one is built.\n      Evidence: somewhere\\REPORT.md, accepted 2026-12-01\n- [ ] Part two is built.\n\n"
        + "**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n"
        + "| builder-card | build-it | owner/build-it | widget-repo |\n\n"
        + "## Decisions\n\n| Date | Decision | By |\n|---|---|---|\n| 2026-11-30 | Widgets are blue | the user |\n";

    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _folder.Write("widget/project.md", TestProjectsFolder.ProjectText("Widget", body: Body));
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private OverviewRequest Request(params Link[] links)
    {
        ProjectFileReading reading = new ProjectFileRepository().Read(_folder.Folder, "widget")!;

        return new OverviewRequest(reading, [], links, "The project is under way.", ["Accept the spec of build-it."])
        {
            MadeAt = new DateTimeOffset(2026, 12, 5, 21, 0, 0, TimeSpan.Zero),
        };
    }

    private static OverviewMade Make(OverviewRequest request) => new OverviewReport(new OverviewRecordFiles()).Make(request);

    private static Link ReportLink(string document, DateTimeOffset? satisfied = null) =>
        new("link-1", LinkKind.ReportsBack, "builder-card", "lead-card", DateTimeOffset.UnixEpoch, "board", document, satisfied)
        {
            LatestReport = new LinkReport(DateTimeOffset.UnixEpoch, "session", document, "done", "done"),
        };

    [Test]
    public void Make_WritesOverviewMd_InTheProjectHomesOverviewFolder()
    {
        OverviewMade made = Make(Request());

        Assert.That(made.Path, Is.EqualTo(Path.Combine(_folder.Home("widget"), "overview", "OVERVIEW.md")));
        Assert.That(File.ReadAllText(made.Path), Is.EqualTo(made.Markdown));
    }

    [Test]
    public void TheReport_QuotesTheObjectiveCriteriaAndDecisions_WordForWord()
    {
        string text = Make(Request()).Markdown;

        Assert.That(text, Does.Contain("> Grow the widget."));
        Assert.That(text, Does.Contain("- [ ] It grows."));
        Assert.That(text, Does.Contain("| 2026-11-30 | Widgets are blue | the user |"));
        Assert.That(text, Does.Contain("> Intro prose about the project."));
    }

    [Test]
    public void TheReport_PutsItsSectionsInTheSpecsOrder()
    {
        string text = Make(Request()).Markdown;
        string[] order =
        [
            "**State:** The project is under way.", "## What it is for", "## How it fits in", "## Where the code is",
            "## The plan at a glance", "## Phases and objectives", "## Design decisions", "## How it works: diagrams from the records",
            "## What blocks it", "## What was built", "## What was learnt", "## What waits, and what is next", "## Words used here",
            "## Where every fact came from",
        ];

        Assert.That(order.Select(heading => text.IndexOf(heading, StringComparison.Ordinal)), Is.Ordered.And.All.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void EachObjective_ShowsItsCriteriaTicked_AndItsEvidence()
    {
        string text = Make(Request()).Markdown;

        Assert.That(text, Does.Contain("#### Objective 1.1: Build it (Under way)"));
        Assert.That(text, Does.Contain("1 of 2 criteria ticked."));
        Assert.That(text, Does.Contain("- [x] Part one is built.\n  Evidence: somewhere\\REPORT.md, accepted 2026-12-01"));
    }

    [Test]
    public void AConfirmedReport_WithNoDeliversLine_IsShownAsAGap()
    {
        string report = _folder.Write("elsewhere/REPORT.md", "# Report\n\nIt is built.\n");

        string text = Make(Request(ReportLink(report, DateTimeOffset.UnixEpoch.AddDays(1)))).Markdown;

        Assert.That(text, Does.Contain("confirmed by the user on 1970-01-02"));
        Assert.That(text, Does.Contain("its report has no `Delivers:` line, so confirming it ticked nothing"));
    }

    [Test]
    public void AReportInTheRecordsFolder_NotReportedBack_IsWrittenNotReported()
    {
        _folder.Write("widget/work/build-it/REPORT.md", "Delivers: 1.1.1\n");

        string text = Make(Request()).Markdown;

        Assert.That(text, Does.Contain("written, not yet reported back"));
    }

    [Test]
    public void AReportedReport_WaitsForTheUser()
    {
        string report = _folder.Write("elsewhere/REPORT.md", "Delivers: 1.1.2\n");

        Assert.That(Make(Request(ReportLink(report))).Markdown, Does.Contain("reported, waiting for the user to confirm it"));
    }

    [Test]
    public void ADiagramInTheRecords_IsCopiedWholeOnce_WithItsSource()
    {
        string diagram = "flowchart TB\n  A[\"one\"] --> B[\"two\"]\n  B --> C";
        string spec = _folder.Write("widget/work/build-it/spec.md", $"# Spec\n\n## How it flows\n\n```mermaid\n{diagram}\n```\n");
        _folder.Write("widget/work/build-it/tasks.md", $"# Tasks\n\n```mermaid\n{diagram}\n```\n");

        string text = Make(Request()).Markdown;

        Assert.That(text, Does.Contain($"*From `{spec}`, under \"How it flows\".*\n\n```mermaid\n{diagram}\n```"));
        Assert.That(text.Split("A[\"one\"] --> B[\"two\"]").Length - 1, Is.EqualTo(1));
    }

    [Test]
    public void WithNoNotes_TheProseSectionsSayNoSessionHasWrittenThem()
    {
        string text = Make(Request()).Markdown;

        Assert.That(text.Split("No session has written this yet").Length - 1, Is.EqualTo(2));
    }

    [Test]
    public void NotesWhoseRecordsHaveMoved_ShowUnderABandSayingWhat()
    {
        OverviewRequest request = Request();
        string brief = new OverviewReport(new OverviewRecordFiles()).NotesBrief(request);
        string snapshot = brief[brief.IndexOf("```json", StringComparison.Ordinal)..(brief.LastIndexOf("```", StringComparison.Ordinal) + 3)]
            .Replace("\"Under way\"", "\"Next\"", StringComparison.Ordinal);
        _folder.Write("widget/overview/notes.md", "# Overview notes\n\nWritten: 2026-11-25\n\n## How it fits in\n\nIt feeds the gadget.\n\n"
            + "## Design decisions in short\n\n- Blue.\n\n## Snapshot\n\n" + snapshot + "\n");

        string text = Make(request).Markdown;

        Assert.That(text, Does.Contain("> Written 25 November 2026; since then 1 objective changed state. Ask a session to refresh it."));
        Assert.That(text, Does.Contain("It feeds the gadget."));
    }

    [Test]
    public void AHomeWithNoRemote_IsMarkedConfidential()
    {
        Assert.That(Make(Request()).Markdown, Does.Contain("**Confidential.**"));
    }

    [Test]
    public void AHomeInARepoWithARemote_IsNotMarkedConfidential()
    {
        _folder.Write(".git/config", "[core]\n\tbare = false\n[remote \"origin\"]\n\turl = https://example.invalid/repo.git\n");

        Assert.That(Make(Request()).Markdown, Does.Not.Contain("Confidential"));
    }

    [Test]
    public void EveryFileRead_IsListedAsASource()
    {
        string text = Make(Request()).Markdown;

        Assert.That(text, Does.Contain($"- `{Path.Combine(_folder.Home("widget"), "project.md")}`"));
    }

    [Test]
    public void TheNotesBrief_NamesTheNotesFile_AndCarriesTheSnapshotToCopy()
    {
        string brief = new OverviewReport(new OverviewRecordFiles()).NotesBrief(Request());

        Assert.That(brief, Does.Contain(Path.Combine(_folder.Home("widget"), "overview", "notes.md")));
        Assert.That(brief, Does.Contain("\"1.1\": \"Under way\""));
        Assert.That(brief, Does.Contain("## How it fits in"));
    }
}
