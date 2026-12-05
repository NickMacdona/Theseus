using System.Text.Json.Nodes;
using Theseus.Model.Diagnostics;
using Theseus.Model.Projects;
using Theseus.Model.Waits;

namespace Theseus.Model.Mcp;

/// <summary>
/// The tools a project's sessions use to tell Theseus where they are and to write project.md's structured lines (1.1f
/// E24, B9; brief, PR 2: Theseus is the only writer of what the reader parses, so sessions never hand-edit it). Each
/// edit goes through <see cref="ProjectFileEditor"/> and <see cref="IProjectRepository"/>: validated, refused with its
/// reason when the file changed since Theseus read it or would not read afterwards, and logged.
/// </summary>
public sealed class ProjectTools
{
    /// <summary>The longest <c>doing</c> now_at takes (E24).</summary>
    public const int DoingLength = 80;

    private const string SkippedPrefix = "skipped:";

    private readonly Func<string, ProjectMember?> _memberOf;
    private readonly Func<string, ProjectFileReading?> _readingOf;
    private readonly StageReportBook _reports;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeZoneInfo _zone;
    private readonly Func<string, Func<string, string>, string> _write;
    private readonly PieceEvents? _pieceEvents;

    /// <summary>Creates the tools.</summary>
    /// <param name="memberOf">A card's project and current piece, by key, or null when no project names it.</param>
    /// <param name="readingOf">A project as last read, by name, or null.</param>
    /// <param name="reports">Where now_at's reports and skips are kept.</param>
    /// <param name="clock">The time now.</param>
    /// <param name="zone">The zone a date is written in; this machine's when null.</param>
    /// <param name="write">
    /// Applies an edit to a project's file, by name, and returns the text written, throwing
    /// <see cref="ProjectEditRefusedException"/> when it is refused. The app passes the board's own edit path, so tools and
    /// the owner's edits are one at a time and each is read back before the next.
    /// </param>
    /// <param name="pieceEvents">Where stage changes and criterion ticks are kept, with their time and who made them (7.3); null keeps none.</param>
    public ProjectTools(Func<string, ProjectMember?> memberOf, Func<string, ProjectFileReading?> readingOf, StageReportBook reports,
        Func<DateTimeOffset> clock, TimeZoneInfo? zone, Func<string, Func<string, string>, string> write,
        PieceEvents? pieceEvents = null)
    {
        _pieceEvents = pieceEvents;
        _write = write;
        _memberOf = memberOf;
        _readingOf = readingOf;
        _reports = reports;
        _clock = clock;
        _zone = zone ?? TimeZoneInfo.Local;
    }

    /// <summary>
    /// Told the key of a card whose session says it is at Verify or Review: its change is ready for review and tests. Called
    /// on the server's thread; null for no one.
    /// </summary>
    public Action<string>? ChecksAsked { get; set; }

    /// <summary>The tools' names.</summary>
    public static IReadOnlyList<string> Names { get; } =
        ["now_at", "record_round", "tick_criterion", "add_objective", "set_criteria", "record_decision", "set_waiting"];

    /// <summary>Runs one of the tools for a session.</summary>
    public ProjectToolOutcome Call(string name, McpSession session, JsonObject arguments)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(arguments);

        if (_memberOf(session.WorkstreamKey) is not { } member || _readingOf(member.Project) is not { IsReadable: true } reading)
        {
            return ProjectToolOutcome.Refused("This workstream is not in a project that reads, so there is nothing to record against.");
        }

        try
        {
            return name switch
            {
                "now_at" => NowAt(session, member, reading, arguments),
                "record_round" => RecordRound(session, reading, arguments),
                "tick_criterion" => TickCriterion(session, reading, arguments),
                "add_objective" => AddObjective(session, reading, arguments),
                "set_criteria" => SetCriteria(session, reading, arguments),
                "record_decision" => RecordDecision(session, reading, arguments),
                "set_waiting" => SetWaiting(session, reading, arguments),
                _ => ProjectToolOutcome.Refused($"Unknown tool: {name}"),
            };
        }
        catch (ProjectEditRefusedException refused)
        {
            TheseusLog.Warning("{Tool} by {Card} in {Project} refused: {Reason}", name, session.WorkstreamKey, member.Project, refused.Message);

            return ProjectToolOutcome.Refused($"Refused: {refused.Message}.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "{Tool} by {Card} in {Project} could not write", name, session.WorkstreamKey, member.Project);

            return ProjectToolOutcome.Refused($"Refused: the file could not be written ({exception.Message}).");
        }
    }

    private ProjectToolOutcome NowAt(McpSession session, ProjectMember member, ProjectFileReading reading, JsonObject arguments)
    {
        string? stageWord = Text(arguments, "stage");
        string? doing = Text(arguments, "doing");

        if (stageWord is null || doing is null)
        {
            return ProjectToolOutcome.Refused("now_at needs a stage and what you are doing.");
        }

        ProjectFile file = reading.File!;
        ProjectObjective? objective = file.ObjectiveOf(member.Slug);
        WorkstreamArtefacts artefacts = reading.Artefacts.GetValueOrDefault(member.Slug) ?? WorkstreamArtefacts.NotStarted(member.Slug);
        PipelineKind? pipeline = objective is null ? null : StageCalculator.PipelineFor(objective.Pipelines, artefacts.Files);
        IReadOnlyList<PipelineStage> stages = pipeline is { } chosen ? StageCalculator.StagesOf(chosen) : [];
        PipelineStage? stage = null;

        if (stages.Count == 0)
        {
            if (!string.Equals(stageWord.Trim(), FreeformStageNode.WorkName, StringComparison.OrdinalIgnoreCase))
            {
                return ProjectToolOutcome.Refused($"{member.Slug} is freeform: its one stage is Work.");
            }
        }
        else if (SkippedStages.StageNamed(stageWord) is { } named && stages.Contains(named))
        {
            stage = named;
        }
        else
        {
            return ProjectToolOutcome.Refused(
                $"{stageWord} is not a stage of {member.Slug}. Its stages are {string.Join(", ", stages.Select(each => Name(pipeline!.Value, each)))}.");
        }

        if (doing.StartsWith(SkippedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string reason = doing[SkippedPrefix.Length..].Trim();

            if (stage is not { } skipped || reason.Length == 0 || reason.Length > 200 || reason.Contains('\n'))
            {
                return ProjectToolOutcome.Refused("A skip names a stage of the pipeline and says why in one line: now_at(stage, \"skipped: <reason>\").");
            }

            // Only the owner passes the spec gate and only the independent check passes Verify, so neither is skipped.
            if (skipped is PipelineStage.Spec or PipelineStage.Verify)
            {
                return ProjectToolOutcome.Refused(
                    $"{stageWord} cannot be skipped: only the owner's acceptance passes the spec gate, and only the independent check passes Verify.");
            }

            _reports.Skip(member.Project, member.Slug, skipped, reason, _clock());
            _pieceEvents?.Stage(session.WorkstreamKey, member, skipped.ToString(), reason, skipped: true);
            TheseusLog.Information("now_at: {Card} skipped {Stage} of {Piece} in {Project}: {Reason}", session.WorkstreamKey, skipped,
                member.Slug, member.Project, reason);

            return new ProjectToolOutcome($"Recorded: {stageWord} of {member.Slug} was skipped ({reason}).");
        }

        if (doing.Length >= DoingLength || doing.Contains('\n'))
        {
            return ProjectToolOutcome.Refused($"Say what you are doing in one line of under {DoingLength} characters.");
        }

        _reports.Report(session.WorkstreamKey, new SessionStageReport(stage, doing, _clock()));
        _pieceEvents?.Stage(session.WorkstreamKey, member, stage?.ToString() ?? FreeformStageNode.WorkName, doing, skipped: false);
        TheseusLog.Information("now_at: {Card} at {Stage} of {Piece}: {Doing}", session.WorkstreamKey, stageWord, member.Slug, doing);

        if (stage is PipelineStage.Verify or PipelineStage.Review)
        {
            ChecksAsked?.Invoke(session.WorkstreamKey);
        }

        return new ProjectToolOutcome($"Recorded: {member.Slug} is at {stageWord}, {doing}. The project view shows it until your next now_at.");
    }

    private ProjectToolOutcome RecordRound(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        string? name = Text(arguments, "name");
        string? why = Text(arguments, "why");
        List<string> objectives = Strings(arguments, "objectives");

        if (name is null || why is null || objectives.Count == 0)
        {
            return ProjectToolOutcome.Refused("record_round needs the round's name, why the requirements changed, and the objectives it adds or reopens.");
        }

        string by = Text(arguments, "by") ?? "Nigel";
        int number = 0;
        Write(reading, text =>
        {
            (string? edited, int round) = ProjectFileEditor.AddRound(text, name, why, by, Today(), objectives);
            number = round;

            return edited;
        });
        Log(session, reading, $"round {number}, {name}, for objectives {string.Join(", ", objectives)}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.Round, name, objective: string.Join(", ", objectives));

        return new ProjectToolOutcome($"Recorded round {number}, {name}, with objectives {string.Join(", ", objectives)} in it.");
    }

    private ProjectToolOutcome TickCriterion(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        if (Criterion(reading, arguments) is not { } at)
        {
            return ProjectToolOutcome.Refused("tick_criterion needs the objective's number, the criterion's number from 1 and its text as the file has it.");
        }

        bool ticked = arguments["ticked"] is JsonValue value && value.TryGetValue<bool>(out bool flag) ? flag : true;
        string? evidence = Text(arguments, "evidence");

        if (ticked && evidence is null)
        {
            return ProjectToolOutcome.Refused("A tick needs its evidence: a one-line pointer to what shows the criterion is met.");
        }

        Write(reading, text =>
        {
            string edited = ProjectFileEditor.SetCriterion(text, at.Objective, at.Index, at.Text, ticked);

            // An unticked criterion keeps no evidence: the pointer said it was met.
            return ProjectFileEditor.SetCriterionNote(edited, at.Objective, at.Index, at.Text, ProjectCriterion.EvidenceLabel,
                ticked ? evidence : null);
        });
        Log(session, reading, $"{(ticked ? "ticked" : "unticked")} criterion {at.Index + 1} of objective {at.Objective}");
        _pieceEvents?.Criterion(reading.Name, at.Objective, at.Index, ticked, session.WorkstreamKey);

        return new ProjectToolOutcome($"{(ticked ? "Ticked" : "Unticked")} criterion {at.Index + 1} of objective {at.Objective}.");
    }

    private ProjectToolOutcome AddObjective(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        string? title = Text(arguments, "title");
        List<string> criteria = Strings(arguments, "criteria");
        List<string> waiting = Strings(arguments, "waiting");

        if (arguments["phase"] is not JsonValue phaseValue || !phaseValue.TryGetValue<int>(out int phase) || title is null)
        {
            return ProjectToolOutcome.Refused("add_objective needs the phase's number and the objective's title.");
        }

        PipelineKind? pipeline = Text(arguments, "pipeline")?.ToLowerInvariant() switch
        {
            null or "[to be chosen]" => null,
            "feature" => PipelineKind.Feature,
            "bug" => PipelineKind.Bug,
            "freeform" => PipelineKind.Freeform,
            var other => throw new ProjectEditRefusedException($"pipeline '{other}' is not feature, bug or freeform"),
        };

        if (waiting.Count > criteria.Count)
        {
            return ProjectToolOutcome.Refused("waiting has one entry per criterion, in the same order; it has more than there are criteria.");
        }

        string? after = Text(arguments, "after");
        PlanState? state = Text(arguments, "state") is { } word
            ? PlanState.All.FirstOrDefault(each => string.Equals(each.Word, word, StringComparison.OrdinalIgnoreCase))
              ?? throw new ProjectEditRefusedException($"state '{word}' is not Done, Under way, Next or Later")
            : null;
        List<CriterionWaiting?> notes = waiting.Select(Waiting).ToList();
        string number = string.Empty;
        string moved = string.Empty;
        Write(reading, text =>
        {
            AddedObjective added = ProjectFileEditor.AddObjective(text, phase, title, criteria, pipeline, after, state);
            string edited = added.Text;
            number = added.Number;
            moved = added.Moved;

            for (int index = 0; index < notes.Count; index++)
            {
                if (notes[index] is { } note)
                {
                    edited = ProjectFileEditor.SetCriterionNote(edited, added.Number, index, criteria[index].Trim(), CriterionWaiting.Label,
                        note.Line[CriterionWaiting.Label.Length..].Trim());
                }
            }

            return after is null
                ? edited
                : ProjectFileEditor.AddDecision(edited, Today(), Inserted(added.Number, title, after, added.Moved), session.WorkstreamKey);
        });
        Log(session, reading, $"objective {number}, {title}{(moved.Length > 0 ? $"; renumbered {moved}" : string.Empty)}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.ObjectiveAdded, title, objective: number);

        return new ProjectToolOutcome(after is null
            ? $"Added objective {number}: {title}, at the end of phase {phase}. Next time, say after which objective it belongs, so the plan keeps the order of work."
            : $"Added objective {number}: {title}, after {after}.{(moved.Length > 0 ? $" Renumbered {moved}, and recorded the move as a decision." : " Recorded it as a decision.")}");
    }

    private static string Inserted(string number, string title, string after, string moved) =>
        $"Objective {number}, {title}, inserted after {after}" + (moved.Length > 0 ? $"; renumbered {moved}" : string.Empty);

    private ProjectToolOutcome SetCriteria(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        string? objective = Text(arguments, "objective");
        List<string> criteria = Strings(arguments, "criteria");
        List<string> waiting = Strings(arguments, "waiting");

        if (objective is null || criteria.Count == 0)
        {
            return ProjectToolOutcome.Refused("set_criteria needs the objective's number and its criteria, one line each.");
        }

        if (waiting.Count > criteria.Count)
        {
            return ProjectToolOutcome.Refused("waiting has one entry per criterion, in the same order; it has more than there are criteria.");
        }

        List<CriterionWaiting?> notes = waiting.Select(Waiting).ToList();
        int first = 0;
        Write(reading, text =>
        {
            (string? edited, int at) = ProjectFileEditor.SetCriteria(text, objective, criteria);
            first = at;

            for (int index = 0; index < notes.Count; index++)
            {
                if (notes[index] is { } note)
                {
                    edited = ProjectFileEditor.SetCriterionNote(edited, objective, at + index, criteria[index].Trim(), CriterionWaiting.Label,
                        note.Line[CriterionWaiting.Label.Length..].Trim());
                }
            }

            return edited;
        });
        string span = criteria.Count == 1 ? $"criterion {first + 1}" : $"criteria {first + 1} to {first + criteria.Count}";
        Log(session, reading, $"{span} of objective {objective}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.CriteriaSet, span, objective, first + 1);

        return new ProjectToolOutcome($"Wrote {span} of objective {objective}.");
    }

    private ProjectToolOutcome RecordDecision(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        string? decision = Text(arguments, "decision");
        string? by = Text(arguments, "by");

        if (decision is null || by is null)
        {
            return ProjectToolOutcome.Refused("record_decision needs the decision and who made it.");
        }

        Write(reading, text => ProjectFileEditor.AddDecision(text, Today(), decision, by));
        Log(session, reading, $"decision by {by}: {decision}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.Decision, decision, detail: by);

        return new ProjectToolOutcome($"Recorded the decision, dated {Today():yyyy-MM-dd}.");
    }

    private ProjectToolOutcome SetWaiting(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        if (Criterion(reading, arguments) is not { } at)
        {
            return ProjectToolOutcome.Refused("set_waiting needs the objective's number, the criterion's number from 1 and its text as the file has it.");
        }

        // The owner is a value of its own; anyone else is named, and the line says "on <who>:", so a wait on someone else is
        // never counted as his.
        string? named = Text(arguments, "who")?.Trim();
        string? who = named?.ToLowerInvariant() is "owner" or "work" or "none" ? named.ToLowerInvariant() : named;
        string? what = Text(arguments, "what");

        if (!WaitingAsk.IsWritableWho(who) || (who == "work" && what is null))
        {
            return ProjectToolOutcome.Refused($"who is owner, work, none, or the name of whoever else it waits on ({WaitingAsk.LongestWho} characters at most, no colon or semicolon); work needs what it waits for.");
        }

        if (who != "none" && reading.File!.Objectives.FirstOrDefault(objective => objective.Number == at.Objective)?.Criteria
                .ElementAtOrDefault(at.Index) is { IsTicked: true })
        {
            return ProjectToolOutcome.Refused("That criterion is ticked, so it waits on no one.");
        }

        // A person is asked a question with its answers, never a topic: "a night to run it" was never answered (1.6b, Nigel
        // 2026-11-27: "I and my colleagues really have no idea what is being asked here").
        if (who is not ("work" or "none"))
        {
            string? question = Text(arguments, "question");
            List<string> options = Strings(arguments, "options").Select(option => option.Trim()).Where(option => option.Length > 0).ToList();

            if (question is null || !question.EndsWith('?') || options.Count < AskOwnerTool.MinOptions || options.Count > AskOwnerTool.MaxOptions
                || options.Any(option => option.IndexOfAny(['|', '[', ']', ';']) >= 0) || question.IndexOfAny(['[', ']', '|']) >= 0)
            {
                return ProjectToolOutcome.Refused("A wait on a person needs question, one sentence a colleague understands with no context, "
                                                  + "ending in \"?\", and options, 2 to 4 short answers each naming an action and its outcome, with no | [ ] or ; (and none of | [ ] in the question). "
                                                  + "For example: question \"Which night can the bug-fixing project run unattended?\", "
                                                  + "options [\"Tonight\", \"Tomorrow night\"]. If the answers cannot be listed, split the question until they can; "
                                                  + "answering in his own words is a last resort.");
            }

            if (Answered(reading, question) is { } answer)
            {
                return ProjectToolOutcome.Refused($"The owner already answered \"{question}\": {answer}. Act on that answer rather than asking again.");
            }

            what = WaitingAsk.Words(question, options, null);
        }

        string? note = who switch { "none" => null, "owner" or "work" => $"{who}: {what}", _ => $"on {who}: {what}" };
        Write(reading, text => ProjectFileEditor.SetCriterionNote(text, at.Objective, at.Index, at.Text, CriterionWaiting.Label, note));
        Log(session, reading, $"criterion {at.Index + 1} of objective {at.Objective} waits on {who}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.Waiting, note ?? "none", at.Objective, at.Index + 1);

        return new ProjectToolOutcome(who == "none"
            ? $"Criterion {at.Index + 1} of objective {at.Objective} no longer says what it waits on."
            : $"Criterion {at.Index + 1} of objective {at.Objective} now waits on {who}: {what}.");
    }

    // The owner's answer to a question, from the Decisions row the Waits window writes, or null when he has not answered it.
    private static string? Answered(ProjectFileReading reading, string question)
    {
        string row = $"{WaitEdits.AnsweredPrefix}{question} → ";

        return reading.Text?.Split('\n').Select(line => line.IndexOf(row, StringComparison.OrdinalIgnoreCase) is var at and >= 0 ? line[(at + row.Length)..] : null)
            .OfType<string>().Select(rest => rest.Split('|')[0].Trim()).FirstOrDefault();
    }

    // A criterion written here may wait on work only: a person is asked through set_waiting, which needs the question and its
    // answers (review of 1.6b, finding 4).
    private static CriterionWaiting? Waiting(string entry)
    {
        if (entry.Trim().Length == 0)
        {
            return null;
        }

        CriterionWaiting waiting = CriterionWaiting.Parse($"{CriterionWaiting.Label} {entry.Trim()}")
                      ?? throw new ProjectEditRefusedException($"waiting entry '{entry}' is not 'work: <what>'");

        return waiting.OwnerAsks.Count > 0
            ? throw new ProjectEditRefusedException(
                $"waiting entry '{entry}' waits on a person: write the criterion without it, then call set_waiting with the question and its options")
            : waiting;
    }

    private static (string Objective, int Index, string Text)? Criterion(ProjectFileReading reading, JsonObject arguments)
    {
        string? objective = Text(arguments, "objective");
        string? text = Text(arguments, "text");

        if (objective is null || text is null || arguments["criterion"] is not JsonValue value || !value.TryGetValue<int>(out int number))
        {
            return null;
        }

        return (objective, number - 1, text);
    }

    private void Write(ProjectFileReading reading, Func<string, string> edit) => _write(reading.Name, edit);

    private static void Log(McpSession session, ProjectFileReading reading, string what) =>
        TheseusLog.Information("{Card} wrote {Project}'s project.md through a tool: {What}", session.WorkstreamKey, reading.Name, what);

    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock(), _zone).DateTime);

    private static string Name(PipelineKind pipeline, PipelineStage stage) => (pipeline, stage) switch
    {
        (PipelineKind.Bug, PipelineStage.Research) => "Reproduce",
        (PipelineKind.Bug, PipelineStage.Spec) => "Rule",
        (PipelineKind.Bug, PipelineStage.Implement) => "Fix",
        (_, PipelineStage.Implement) => "Build",
        (_, PipelineStage.Compound) => "Lessons",
        _ => stage.ToString(),
    };

    private static string? Text(JsonObject arguments, string name) =>
        arguments[name] is JsonValue value && value.TryGetValue<string>(out string? text) && text.Trim().Length > 0 ? text.Trim() : null;

    private static List<string> Strings(JsonObject arguments, string name) =>
        arguments[name] is JsonArray array
            ? [.. array.Select(item => item is JsonValue value && value.TryGetValue<string>(out string? text) ? text : string.Empty)]
            : [];
}
