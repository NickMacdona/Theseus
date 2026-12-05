using Theseus.App.ViewModels;
using Theseus.Model.Links;
using Theseus.Model.Markdown;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The report desk: a report between steps is accepted by Theseus when its card reports, the finished one waits for the
/// user, and a send-back reaches its card as its next instruction and its lead in events().
/// </summary>
[TestFixture]
public class ReportDeskTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Table = "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n";

    private readonly List<string> _acceptedBetween = [];
    private readonly List<(string Card, string Text)> _delivered = [];
    private readonly List<(string Card, string Text)> _logged = [];
    private List<Link> _links = [];
    private bool _coding;
    private bool _converged;
    private readonly List<string> _notices = [];
    private Func<string, Task<IReadOnlyList<DiagramFault>>>? _diagramFaults;
    private string _folder = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("report-desk").FullName;
        _acceptedBetween.Clear();
        _delivered.Clear();
        _logged.Clear();
        _links = [];
        _coding = false;
        _converged = false;
        _notices.Clear();
        _diagramFaults = null;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    private static ProjectFileReading Reading() => ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body:
        "## Phase 1: Easy (Under way)\n\n### Objective 1.1: Plan (Under way)\n- [ ] One.\n\n**Pipeline:** freeform\n" + Table
        + "| first | first | nigel/first | Theseus |\n| second | second | nigel/second | Theseus |\n"));

    private static Link Report(string from) =>
        new($"lk-{from}", LinkKind.ReportsBack, from, "lead", Nine, "board",
            LatestReport: new LinkReport(Nine, "session", $@"C:\work\{from}\REPORT.md", "Done.", "done"));

    private ReportDesk Desk() => new(new ReportDeskShell
    {
        Links = () => _links,
        OpenFile = _ => { },
        Notice = _notices.Add,
        DiagramFaultsIn = _diagramFaults,
        TitleOf = key => key == "first" ? "First step" : key,
        AcceptBetweenSteps = id =>
        {
            _acceptedBetween.Add(id);

            return null;
        },
        Confirm = _ => null,
        Reject = (_, _) => null,
        WriteProjectFile = (_, edit) => edit(string.Empty),
        PieceEvents = () => null,
        Now = () => Nine,
        CardOfPiece = (_, slug) => slug,
        LogFor = (card, text) => _logged.Add((card, text)),
        Deliver = (card, text) =>
        {
            _delivered.Add((card, text));

            return $"{card} is told with its next turn.";
        },
        ChecksSummaryOf = _ => null,
        CheckStepOf = key => _coding ? new CheckStepFacts(key, key, key, _folder, string.Empty, string.Empty, Nine) : null,
        ChecksConverged = _ => _converged,
        MemberOf = key => new ProjectMember("p", key),
        ReadingOf = _ => Reading(),
    }, new SentBackBook(Path.Combine(_folder, "sent-back.json")));

    [Test]
    public void AReportBetweenSteps_IsAcceptedByTheseus_WhenItsCardReports_AndIsNotTheUsers()
    {
        _links = [Report("first")];
        ReportDesk desk = Desk();

        desk.Reported("first");

        Assert.That(_acceptedBetween, Is.EqualTo(new[] { "lk-first" }));
        Assert.That(desk.IsOwnersToAccept(_links[0]), Is.False);
    }

    [Test]
    public async Task AReportBetweenSteps_WithADiagramThatDoesNotDraw_IsNotAcceptedByTheseus_AndTheUserIsTold()
    {
        DiagramFault fault = new(5, new DiagramProblem(3, "an arrow with nothing after it", "Parse error on line 4"));
        TaskCompletionSource<IReadOnlyList<DiagramFault>> checking = new();
        _diagramFaults = _ => checking.Task;
        _links = [ReportWithDiagram("first")];
        ReportDesk desk = Desk();

        desk.Reported("first");
        checking.SetResult([fault]);
        await Task.Yield();

        Assert.That(_acceptedBetween, Is.Empty);
        Assert.That(_notices, Is.EqualTo(new[] { $"First step's report was not accepted between steps: {fault.Sentence}" }));
    }

    [Test]
    public async Task AReportBetweenSteps_WhoseDiagramsAllDraw_IsAcceptedByTheseus()
    {
        _diagramFaults = _ => Task.FromResult<IReadOnlyList<DiagramFault>>([]);
        _links = [ReportWithDiagram("first")];
        ReportDesk desk = Desk();

        desk.Reported("first");
        await Task.Yield();

        Assert.That(_acceptedBetween, Is.EqualTo(new[] { "lk-first" }));
    }

    private Link ReportWithDiagram(string from)
    {
        string document = Path.Combine(_folder, $"{from}-REPORT.md");
        File.WriteAllText(document, "# Report\n\nThe flow:\n\n```mermaid\nflowchart TB\n  A -->\n```\n");

        return Report(from) with { LatestReport = Report(from).LatestReport! with { Document = document } };
    }

    [Test]
    public void ACodingStepsReport_WaitsForItsChecks_AndIsAcceptedWhenAPassLeavesThemAgreeing()
    {
        _coding = true;
        _links = [Report("first")];
        ReportDesk desk = Desk();

        desk.Reported("first");

        Assert.That(_acceptedBetween, Is.Empty, "its checks have not agreed yet");

        _converged = true;
        desk.ChecksPassed("first");

        Assert.That(_acceptedBetween, Is.EqualTo(new[] { "lk-first" }));
    }

    [Test]
    public void TheFinishedReport_IsLeftForTheUser()
    {
        _links = [Report("first") with { SatisfiedUtc = Nine }, Report("second")];
        ReportDesk desk = Desk();

        desk.Reported("second");

        Assert.That(_acceptedBetween, Is.Empty);
        Assert.That(desk.IsOwnersToAccept(_links[1]), Is.True);
    }

    [Test]
    public void SendingASpecBack_GivesTheCardTheReason_AndShowsItUntilTheCardReports()
    {
        ReportDesk desk = Desk();
        SpecAtGate spec = new("p", "first", "abcdef1234", "spec text", new WorkstreamSource(null));

        string told = desk.SendBackSpec(spec, "split criterion 2");

        Assert.That(told, Is.EqualTo("first is told with its next turn."));
        Assert.That(_delivered.Single().Text, Does.StartWith("The user sent your spec back: split criterion 2."));
        Assert.That(desk.SentBackLine("first"), Is.EqualTo("Sent back: split criterion 2"));

        desk.SpecAccepted("first");

        Assert.That(desk.SentBackLine("first"), Is.Null, "accepting the reworked spec answers it");
    }

    [Test]
    public void AReportSentBack_IsAnsweredByTheNextReport_NotByAcceptingASpec()
    {
        _links = [Report("first") with { SatisfiedUtc = Nine }, Report("second")];
        ReportDesk desk = Desk();
        ReportWindowViewModel? window = null;
        desk.Show = shown => window = shown;
        desk.Open("lk-second");

        window!.AskSendBackCommand.Execute(null);
        window.Reason = "redo the scenarios";
        window.SendBackCommand.Execute(null);
        desk.SpecAccepted("second");

        Assert.That(desk.SentBackLine("second"), Is.EqualTo("Sent back: redo the scenarios"));
        Assert.That(_delivered.Single().Card, Is.EqualTo("second"));

        desk.Reported("second");

        Assert.That(desk.SentBackLine("second"), Is.Null);
    }
}
