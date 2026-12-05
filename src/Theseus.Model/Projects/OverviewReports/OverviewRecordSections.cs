namespace Theseus.Model.Projects;

/// <summary>
/// The sections of an overview drawn from the project's wider records: its decisions, the diagrams in its documents, what
/// blocks it, what was built and learnt, what comes next, the words it uses and where every fact came from.
/// </summary>
public sealed class OverviewRecordSections
{
    private const string Lessons = "lessons.md";
    private const string Proposals = "proposals";
    private readonly OverviewRequest _request;
    private readonly OverviewReading _records;
    private readonly ProjectFileSections _sections;

    /// <summary>Creates the sections for a request, over the records it reads and the project file's sections.</summary>
    public OverviewRecordSections(OverviewRequest request, OverviewReading records, ProjectFileSections sections)
    {
        _request = request ?? throw new ArgumentNullException(nameof(request));
        _records = records ?? throw new ArgumentNullException(nameof(records));
        _sections = sections ?? throw new ArgumentNullException(nameof(sections));
    }

    private IEnumerable<string> RecordsFolders => _request.File.Workstreams
        .Select(row => _request.Pieces.FirstOrDefault(piece => string.Equals(piece.Name, row.Slug, StringComparison.OrdinalIgnoreCase))
            ?.RecordsFolder ?? Path.Combine(_request.Home, WorkstreamArtefacts.WorkFolder, row.Slug))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Writes the decisions as recorded, then the session's summary of them.</summary>
    public void Decisions(OverviewMarkdown text, OverviewNotes? notes)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "Design decisions").Heading(3, "As recorded");
        string recorded = _sections.Section("Decisions");
        text.Block(recorded.Length > 0 ? recorded : "None recorded: the project file has no Decisions section.");
        text.Heading(3, "In short");
        Prose(text, notes, notes?.DecisionsInShort);
    }

    /// <summary>Writes a session's prose under its band, or says none is written.</summary>
    public void Prose(OverviewMarkdown text, OverviewNotes? notes, string? prose)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (notes is null || string.IsNullOrWhiteSpace(prose))
        {
            text.Block($"*No session has written this yet. Ask a session to write it.* Its prose is kept in {text.Code(NotesPath)}.");

            return;
        }

        text.Block($"> {notes.Band(_sections.SnapshotOf(_request.File))}").Block(prose);
    }

    /// <summary>Where the session's prose is kept.</summary>
    public string NotesPath => Path.Combine(_request.Home, OverviewMade.Folder, OverviewNotes.FileName);

    /// <summary>Writes every diagram in the project's documents, each whole, with its source.</summary>
    public void Diagrams(OverviewMarkdown text, IEnumerable<string> reports)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(reports);

        DiagramCollection collection = new(_records);

        foreach (string folder in RecordsFolders)
        {
            foreach (string file in _records.MarkdownFilesIn(folder))
            {
                collection.From(file);
            }
        }

        foreach (string brief in _request.File.Workstreams.SelectMany(row => _records.MarkdownFilesIn(Path.Combine(_request.Home, Proposals, row.Slug))))
        {
            collection.From(brief);
        }

        foreach (string report in reports)
        {
            collection.From(report);
        }

        text.Heading(2, "How it works: diagrams from the records");

        if (collection.Found.Count == 0)
        {
            text.Block("None: no spec, report, plan or brief of the project holds a diagram.");

            return;
        }

        text.Block(collection.Found.Count == 1 ? "One diagram, copied whole from where it was written." : $"{collection.Found.Count} diagrams, each copied whole from where it was written.");

        foreach (CollectedDiagram diagram in collection.Found)
        {
            text.Block(diagram.Heading.Length > 0
                    ? $"*From {text.Code(diagram.Source)}, under \"{diagram.Heading}\".*"
                    : $"*From {text.Code(diagram.Source)}.*")
                .Fenced("mermaid", diagram.Text);
        }
    }

    /// <summary>Writes what blocks the project, what waits, and the records that leave gaps.</summary>
    public void Blocks(OverviewMarkdown text, IReadOnlyList<string> gaps)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(gaps);

        text.Heading(2, "What blocks it, and what is still open");
        List<string> blocked = [.. _request.Pieces.Where(piece => piece.Card is { IsBlocked: true })
            .Select(piece => $"{piece.Card!.Title} is marked blocked.")];
        List<string> asks = [.. _request.File.Objectives.SelectMany(objective => objective.Criteria
            .Where(criterion => !criterion.IsTicked && criterion.Waiting is not null)
            .Select(criterion => $"Objective {objective.Number}: \"{criterion.Text}\" waits on someone."))];
        text.Block(blocked.Count + _request.Waits.Count + asks.Count == 0 ? "Nothing is marked blocked, and nothing waits for the user." : "Open now:")
            .Bullets([.. blocked, .. _request.Waits, .. _request.ForTheLead, .. asks]);

        if (gaps.Count > 0)
        {
            text.Block("Where the records are missing or disagree:").Bullets(gaps);
        }
    }

    /// <summary>Writes what was built, with the evidence each ticked criterion names, and each coding step's checks.</summary>
    public void Built(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "What was built");
        List<IReadOnlyList<string>> rows = [.. _request.File.Objectives.SelectMany(objective => objective.Criteria
            .Where(criterion => criterion.IsTicked)
            .Select(criterion => (IReadOnlyList<string>)[objective.Number, criterion.Text, criterion.Evidence ?? "none named"]))];
        text.Block(rows.Count == 0 ? "No criterion is ticked yet." : rows.Count == 1 ? "One criterion is ticked, with the evidence it names." : $"{rows.Count} criteria are ticked, each with the evidence it names.")
            .Table(["Objective", "Criterion", "Evidence"], rows);
        List<IReadOnlyList<string>> checks = [.. _request.Pieces.Where(piece => piece.Checks.HasAny)
            .Select(piece => (IReadOnlyList<string>)[piece.Card?.Title ?? piece.Name, piece.Checks.Summary])];
        text.Block(checks.Count == 0 ? "Review and tests: no coding step has run its checks." : "Review and tests of each coding step:")
            .Table(["Workstream", "Passes"], checks);
    }

    /// <summary>Writes what was learnt: each lessons file, with its first line.</summary>
    public void Learnt(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "What was learnt");
        List<string> lessons = [];

        foreach (string folder in RecordsFolders)
        {
            string path = Path.Combine(folder, Lessons);

            if (_records.Read(path) is { } lesson)
            {
                string first = lesson.Split('\n').Select(line => line.Trim().TrimStart('#', ' ')).FirstOrDefault(line => line.Length > 0) ?? string.Empty;
                lessons.Add($"{text.Code(path)}: {first}");
            }
        }

        text.Block(lessons.Count == 0 ? "None recorded: no workstream wrote a lessons file." : lessons.Count == 1 ? "One lessons file:" : $"{lessons.Count} lessons files:")
            .Bullets(lessons);
    }

    /// <summary>Writes what waits, and the next objectives in the order of work.</summary>
    public void Next(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "What waits, and what is next");
        PlanDiagram plan = new(_request.File);
        List<string> next = [.. _request.File.Objectives.Where(objective => !objective.IsDone).Take(5)
            .Select(objective => $"Objective {objective.Number}: {objective.Title} ({plan.StateOf(objective)})")];

        if (_request.IsStopped)
        {
            text.Block("The project is stopped: nothing moves until the user starts it again.");
        }

        text.Block(next.Count == 0 ? "Every objective is met." : "The next objectives, in the order of work:").Bullets(next);
    }

    /// <summary>Writes the words the report uses.</summary>
    public void Words(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "Words used here").Bullets(
        [
            "**Phase**: a stage of the project with one exit gate; **objective**: a part of a phase with its own criteria.",
            "**Criterion ticked**: the user confirmed a report that named it on its `Delivers:` line.",
            "**Reported, confirmed, sent back**: a session sent its report; the user then confirmed it on the board, or sent it back with a reason.",
            "**Workstream**: a card on the board, whose session does one piece of the work.",
        ]);
    }

    /// <summary>Writes the list of every file read, and the board.</summary>
    public void Sources(OverviewMarkdown text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Heading(2, "Where every fact came from")
            .Bullets([.. _records.Sources.Select(text.Code), "The board: each card, each link and each report's state, as at the time above."]);
    }
}
