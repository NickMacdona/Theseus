using System.Globalization;

namespace Theseus.Model.Projects;

/// <summary>
/// A project's overview report, for a reader new to it: assembled from the project file, the board and the project's
/// records each time it is made, so it is true to them at that moment, with a session's prose where code cannot write
/// it. Written to <c>overview\OVERVIEW.md</c> in the project's home.
/// </summary>
public sealed class OverviewReport
{
    private readonly IOverviewRecords _records;

    /// <summary>Creates the report over the records it reads and writes.</summary>
    public OverviewReport(IOverviewRecords records) => _records = records ?? throw new ArgumentNullException(nameof(records));

    /// <summary>Makes the report and writes it.</summary>
    public OverviewMade Make(OverviewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        OverviewReading records = new(_records);
        string projectPath = Path.Combine(request.Home, ProjectFile.FileName);
        string projectText = request.Reading.Text ?? records.Read(projectPath) ?? string.Empty;
        records.Read(projectPath);
        ProjectFileSections sections = new(projectText);
        OverviewRecordSections recorded = new(request, records, sections);
        OverviewNotes? notes = records.Read(recorded.NotesPath) is { } notesText ? new OverviewNotes(notesText) : null;
        OverviewPlanSections plan = new(request, new WorkstreamReports(request.Links, records));
        bool confidential = !_records.HasRemote(request.Home);
        OverviewMarkdown text = new();

        Head(text, request, confidential);
        Purpose(text, sections);
        FitsIn(text, sections, recorded, notes);
        Code(text, request, sections);
        plan.AtAGlance(text);
        plan.PhasesAndObjectives(text);
        recorded.Decisions(text, notes);
        recorded.Diagrams(text, plan.Reports);
        recorded.Blocks(text, plan.Gaps);
        recorded.Built(text);
        recorded.Learnt(text);
        recorded.Next(text);
        recorded.Words(text);
        recorded.Sources(text);

        if (confidential)
        {
            text.Block("> **Confidential.** The project's home has no remote, so its records may not be meant to leave this "
                       + "machine. Share this report only with people who may see them.");
        }

        string path = Path.Combine(request.Home, OverviewMade.Folder, OverviewMade.FileName);
        string markdown = text.ToString();
        _records.Write(path, markdown);

        return new OverviewMade(path, markdown);
    }

    /// <summary>The brief a session is given to write the report's prose.</summary>
    public string NotesBrief(OverviewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ProjectFileSections sections = new(request.Reading.Text ?? _records.ReadText(Path.Combine(request.Home, ProjectFile.FileName)) ?? string.Empty);

        return new OverviewNotesBrief(request.File.Title, Path.Combine(request.Home, OverviewMade.Folder, OverviewNotes.FileName),
            sections.SnapshotOf(request.File)).Text;
    }

    private static void Head(OverviewMarkdown text, OverviewRequest request, bool confidential)
    {
        ProjectFile file = request.File;
        text.Heading(1, $"{file.Title}: project overview")
            .Block($"Made {request.MadeAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} from the project's records and the "
                   + "board as they stood then. It is a copy: it does not change when they do.")
            .Block($"**State:** {request.StateLine}");

        if (request.IsStopped)
        {
            text.Block("**The project is stopped.** Nothing moves until the user starts it again.");
        }

        text.Block($"{file.ObjectivesDone} of {file.Objectives.Count} objectives met, in {file.Phases.Count} phases. "
                   + (file.CurrentPhase is { } phase ? $"It is in phase {phase.Number}, {phase.Name}." : "Every objective is met."));

        if (confidential)
        {
            text.Block("> **Confidential:** the project's home has no remote.");
        }
    }

    private static void Purpose(OverviewMarkdown text, ProjectFileSections sections)
    {
        text.Heading(2, "What it is for");
        string objective = sections.Section("Objective");
        text.Block(objective.Length > 0 ? QuoteOf(objective) : "The project file states no objective.");
        string criteria = sections.Section("Acceptance criteria");
        text.Block(criteria.Length > 0 ? "It is done when:" : "The project file states no acceptance criteria.");

        if (criteria.Length > 0)
        {
            text.Block(criteria);
        }
    }

    private static void FitsIn(OverviewMarkdown text, ProjectFileSections sections, OverviewRecordSections recorded, OverviewNotes? notes)
    {
        text.Heading(2, "How it fits in");
        recorded.Prose(text, notes, notes?.HowItFitsIn);

        if (sections.Intro.Length > 0)
        {
            text.Block("What the project file says under its title:").Block(QuoteOf(sections.Intro));
        }

        string related = sections.Section("Related projects");

        if (related.Length > 0)
        {
            text.Heading(3, "Related projects").Block(related);
        }
    }

    private static void Code(OverviewMarkdown text, OverviewRequest request, ProjectFileSections sections)
    {
        text.Heading(2, "Where the code is");
        string repos = sections.Section("Repos");
        text.Block(repos.Length > 0 ? repos : "The project file has no Repos section.")
            .Block($"The primary branch is {text.Code(request.File.PrimaryBranch)}. The workstreams' branches, each with its repos:")
            .Table(["Branch", "Repos", "Workstreams on it"], request.File.Workstreams
                .Where(row => row.Branch.Length > 0 && !row.Branch.StartsWith("none", StringComparison.OrdinalIgnoreCase))
                .GroupBy(row => row.Branch, StringComparer.OrdinalIgnoreCase)
                .Select(branch => (IReadOnlyList<string>)[branch.Key, string.Join(", ", branch.Select(row => row.Repos).Distinct(StringComparer.OrdinalIgnoreCase)),
                    branch.Count().ToString(CultureInfo.InvariantCulture)]));
    }

    private static string QuoteOf(string text) => string.Join('\n', text.Split('\n').Select(line => $"> {line}".TrimEnd()));
}
