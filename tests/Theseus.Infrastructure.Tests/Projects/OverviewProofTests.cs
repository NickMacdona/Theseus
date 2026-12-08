using System.Diagnostics;
using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Links;
using Theseus.Model.Markdown;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// Makes the overview report, and its PDF, of real projects on this machine, from their homes and a copy of the board's
/// links. Explicit: it names no machine path, so it is given the folders by THESEUS_PROOF_PROJECTS (the projects folder),
/// THESEUS_PROOF_LINKS (a copy of links.json) and THESEUS_PROOF_NAMES (the project homes, comma separated).
/// </summary>
[TestFixture]
[Explicit("Writes overview reports into real project homes")]
public class OverviewProofTests
{
    [Test]
    public async Task EachNamedProject_GetsItsOverview_AsMarkdownAndPdf()
    {
        string projects = Needed("THESEUS_PROOF_PROJECTS");
        IReadOnlyList<Link> links = new LinkStateStore(Needed("THESEUS_PROOF_LINKS")).Load();
        string work = Path.Combine(Path.GetTempPath(), "theseus-proof-" + Guid.NewGuid().ToString("N"));
        string edge = new EdgeExecutable().Find() ?? throw new InconclusiveException("Microsoft Edge is not installed here.");
        IDiagramDrawing drawing = new KeptDiagramDrawing(new EdgeDiagramDrawing(Path.Combine(work, "page"), () => edge, TimeSpan.FromSeconds(120)),
            Path.Combine(work, "kept"), DiagramPage.MermaidVersion);
        OverviewPdf pdf = new(drawing, new EdgePdfPrinting(Path.Combine(work, "pdf"), () => edge, TimeSpan.FromSeconds(180)));
        IReadOnlyList<ProjectFileReading> readings = new ProjectFileRepository().ReadAll(projects);
        ProjectSet set = new(readings, ProjectMembers.From(readings), new ProjectBoardFacts([], [], [], links, StageReports.None));

        foreach (string name in Needed("THESEUS_PROOF_NAMES").Split(','))
        {
            Project project = set.Named(name.Trim()) ?? throw new InconclusiveException($"{name} does not read.");
            ProjectOverview overview = project.Overview(new ProjectOverviewFacts([], [], key => key));
            OverviewRequest request = new(project.Reading, project.Pieces, links, overview.Sentence, [.. overview.Waits.Select(wait => wait.Text)])
            {
                ForTheLead = overview.ForTheLead,
                MadeAt = DateTimeOffset.Now,
            };
            Stopwatch clock = Stopwatch.StartNew();
            OverviewMade made = new OverviewReport(new OverviewRecordFiles()).Make(request);
            long markdown = clock.ElapsedMilliseconds;
            string saved = await pdf.SaveAsync(made, $"{project.File.Title}: overview report", CancellationToken.None);
            TestContext.Out.WriteLine($"{name}: {made.Path} in {markdown} ms, {made.Markdown.Length} characters; "
                                      + $"{saved} in {clock.ElapsedMilliseconds - markdown} ms, {new FileInfo(saved).Length} bytes");
        }
    }

    private static string Needed(string variable) =>
        Environment.GetEnvironmentVariable(variable) ?? throw new InconclusiveException($"{variable} is not set.");
}
