using System.Text.Json.Nodes;
using Theseus.Model.Diagnostics;
using Theseus.Model.Projects;

namespace Theseus.Model.Mcp;

/// <summary>
/// The tools a project's sessions use to tell Theseus where they are and to write project.md's structured lines: Theseus
/// is the only writer of what the reader parses, so sessions never hand-edit it. Each
/// change is the project's own (<see cref="Project"/>), which checks its rule and refuses with a typed reason, written by
/// <see cref="ProjectFileChanges"/> through <see cref="IProjectRepository"/>: refused when the file changed since Theseus
/// read it or would not read afterwards, and logged.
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

        if (name is null || why is null)
        {
            return ProjectToolOutcome.Refused("record_round needs the round's name, why the requirements changed, and the objectives it adds or reopens.");
        }

        RoundRecord round = new RoundRecord(name, why, Text(arguments, "by") ?? "Owner", Today(), objectives);
        int number = 0;
        Write(reading, text =>
        {
            (string edited, number) = new ProjectFileChanges(text).Write(new Project(reading.Name, text).RecordRound(round).OrRefuse());

            return edited;
        });
        Log(session, reading, $"round {number}, {name}, for objectives {string.Join(", ", objectives)}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.Round, name, objective: string.Join(", ", objectives));

        return new ProjectToolOutcome($"Recorded round {number}, {name}, with objectives {string.Join(", ", objectives)} in it.");
    }

    private ProjectToolOutcome TickCriterion(McpSession session, ProjectFileReading reading, JsonObject arguments)
    {
        if (Criterion(arguments) is not { } at)
        {
            return ProjectToolOutcome.Refused("tick_criterion needs the objective's number, the criterion's number from 1 and its text as the file has it.");
        }

        bool ticked = arguments["ticked"] is JsonValue value && value.TryGetValue<bool>(out bool flag) ? flag : true;
        string? evidence = Text(arguments, "evidence");
        Write(reading, text => new ProjectFileChanges(text).Write(new Project(reading.Name, text).TickCriterion(at.Objective, at.Index, at.Text, ticked, evidence).OrRefuse()));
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
        string? after = Text(arguments, "after");
        PlanState? state = Text(arguments, "state") is { } word
            ? PlanState.All.FirstOrDefault(each => string.Equals(each.Word, word, StringComparison.OrdinalIgnoreCase))
              ?? throw new ProjectEditRefusedException($"state '{word}' is not Done, Under way, Next or Later")
            : null;
        string number = string.Empty;
        string moved = string.Empty;
        Write(reading, text =>
        {
            AddedObjective added = new ProjectFileChanges(text).Write(new Project(reading.Name, text).AddObjective(phase, title, criteria, waiting, after, pipeline, state).OrRefuse());
            number = added.Number;
            moved = added.Moved;

            return after is null
                ? added.Text
                : ProjectFileEditor.AddDecision(added.Text, Today(), Inserted(added.Number, title, after, added.Moved), session.WorkstreamKey);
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

        if (objective is null)
        {
            return ProjectToolOutcome.Refused("set_criteria needs the objective's number and its criteria, one line each.");
        }

        int first = 0;
        Write(reading, text =>
        {
            (string edited, first) = new ProjectFileChanges(text).Write(new Project(reading.Name, text).SetCriteria(objective, criteria, waiting).OrRefuse());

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
        if (Criterion(arguments) is not { } at)
        {
            return ProjectToolOutcome.Refused("set_waiting needs the objective's number, the criterion's number from 1 and its text as the file has it.");
        }

        WaitingRequest ask = new WaitingRequest(Text(arguments, "who"), Text(arguments, "what"), Text(arguments, "question"), Strings(arguments, "options"));
        WaitingChange? written = null;
        Write(reading, text =>
        {
            written = new Project(reading.Name, text).SetWaiting(at.Objective, at.Index, at.Text, ask).OrRefuse();

            return new ProjectFileChanges(text).Write(written);
        });
        Log(session, reading, $"criterion {at.Index + 1} of objective {at.Objective} waits on {written!.Who}");
        _pieceEvents?.Wrote(session.WorkstreamKey, reading.Name, PieceEventKind.Waiting, written.Note ?? "none", at.Objective, at.Index + 1);

        return new ProjectToolOutcome(written.IsNone
            ? $"Criterion {at.Index + 1} of objective {at.Objective} no longer says what it waits on."
            : $"Criterion {at.Index + 1} of objective {at.Objective} now waits on {written.Who}: {written.What}.");
    }

    private static (string Objective, int Index, string Text)? Criterion(JsonObject arguments)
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
