using System.Text;
using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.Performance;

/// <summary>
/// Making the overview report of a project the size of Theseus's own: 11 phases, 71 objectives, 110 workstreams with a
/// spec and a report each, and 60 diagrams among them. It reads every record and writes OVERVIEW.md, as the button does
/// off the window's thread.
/// </summary>
internal sealed class OverviewReportMeasure : IDisposable
{
    private const int Phases = 11;
    private const int Objectives = 71;
    private readonly TestProjectsFolder _folder = TestProjectsFolder.Create();
    private readonly OverviewRequest _request;
    private readonly OverviewReport _report = new(new OverviewRecordFiles());

    public OverviewReportMeasure()
    {
        StringBuilder body = new("Prose under the title.\n\n## Objective\n\nGrow.\n\n## Acceptance criteria\n\n- [ ] Grown.\n\n"
                                 + "## Repos\n\n| Repo | Role |\n|---|---|\n| a-repo | code |\n\n");
        int workstream = 0;

        for (int objective = 0; objective < Objectives; objective++)
        {
            int phase = objective * Phases / Objectives + 1;

            if (objective == 0 || (objective - 1) * Phases / Objectives + 1 != phase)
            {
                body.Append($"## Phase {phase}: Phase {phase} (Next)\n\n**Exit gate:** the user accepts it.\n\n");
            }

            body.Append($"### Objective {phase}.{objective + 1}: Objective {objective + 1} (Next)\n\n")
                .Append("- [x] One is met.\n      Evidence: a report, accepted 2026-12-01\n- [ ] Two.\n- [ ] Three.\n\n")
                .Append("**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n");

            for (int row = 0; row < (objective % 2 == 0 ? 2 : 1); row++, workstream++)
            {
                body.Append($"| card-{workstream} | piece-{workstream} | owner/piece-{workstream} | a-repo |\n");
                _folder.Write($"big/work/piece-{workstream}/spec.md", Document(workstream, workstream < 60));
                _folder.Write($"big/work/piece-{workstream}/REPORT.md", $"Delivers: {phase}.{objective + 1}.1\n\n" + Document(workstream, false));
            }

            body.Append('\n');
        }

        body.Append("## Decisions\n\n| Date | Decision | By |\n|---|---|---|\n")
            .Append(string.Concat(Enumerable.Range(0, 20).Select(index => $"| 2026-11-{index + 1:00} | Decision {index} | the user |\n")));
        _folder.Write("big/project.md", TestProjectsFolder.ProjectText("Big", body: body.ToString()));
        ProjectFileReading reading = new ProjectFileRepository().Read(_folder.Folder, "big")!;
        _request = new OverviewRequest(reading, [], [], "Nothing is moving.", []);
    }

    public Measure Measure(string name) => new(name, () => _report.Make(_request));

    public void Dispose() => _folder.Dispose();

    private static string Document(int index, bool withDiagram) =>
        $"# Piece {index}\n\n" + string.Concat(Enumerable.Range(0, 30).Select(line => $"Line {line} of the document, with **bold** text.\n\n"))
        + (withDiagram ? $"## How it works\n\n```mermaid\nflowchart TB\n  A{index}[\"Start {index}\"] --> B{index}[\"End\"]\n```\n" : string.Empty);
}
