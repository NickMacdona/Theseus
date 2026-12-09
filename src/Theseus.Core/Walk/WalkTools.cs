using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mcp;

namespace Theseus.Core.Walk;

/// <summary>The session's side of a pass: recording the cases it walks while its card is in a pack stage.</summary>
public static class WalkTools
{
    public const string Record = "record_case";
    public const string List = "list_cases";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(WalkService service) =>
    [
        new RecordTool(service),
        new ListTool(service),
    ];

    public static JsonObject Describe(WalkCase walkCase)
    {
        ArgumentNullException.ThrowIfNull(walkCase);

        JsonObject described = Describe(walkCase.Latest);
        described.Insert(0, "name", walkCase.Name);
        described["earlier"] = new JsonArray([.. walkCase.Earlier.Select(record => (JsonNode?)Describe(record))]);

        return described;
    }

    public static JsonObject Describe(WalkPass pass)
    {
        ArgumentNullException.ThrowIfNull(pass);

        CaseCounts counts = pass.Counts;

        return new JsonObject
        {
            ["stage"] = pass.Stage,
            ["startedUtc"] = pass.StartedUtc,
            ["counts"] = new JsonObject
            {
                ["total"] = counts.Total,
                ["passed"] = counts.Passed,
                ["failed"] = counts.Failed,
                ["blocked"] = counts.Blocked,
                ["skipped"] = counts.Skipped,
            },
            ["summary"] = Summary(counts),
        };
    }

    private static string Summary(CaseCounts counts) => counts.Total switch
    {
        0 => "No cases recorded in this pass.",
        1 => $"1 case: {counts.Text}.",
        _ => $"{counts.Total} cases: {counts.Text}.",
    };

    private static JsonObject Describe(CaseRecord record) => new()
    {
        ["result"] = WalkService.ResultNames[(int)record.Result],
        ["note"] = record.Note,
        ["evidence"] = record.Evidence,
        ["recordedUtc"] = record.RecordedUtc,
    };

    private static JsonObject Refusal(string text) => McpToolContent.Result(text, isError: true);

    private sealed class RecordTool(WalkService service) : IMcpTool
    {
        public string Name => Record;

        public JsonObject Descriptor => McpToolContent.Descriptor(Record,
            "Records the result of a named case in the current pass of this session's card, the pass being the card's present stay "
            + "in a pack stage. Recording a name again replaces its result and keeps the earlier results with their times. "
            + $"A pass holds at most {WalkService.MaxCasesPerPass} cases and a case at most {WalkService.MaxResultsPerCase} results. "
            + "Returns the case as recorded and the pass's counts. Outside a pack stage it records nothing.",
            new JsonObject
            {
                ["name"] = McpToolContent.Property($"The case's name, at most {WalkService.MaxNameLength} characters; matched without regard to case."),
                ["result"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray([.. WalkService.ResultNames.Select(name => (JsonNode?)name)]),
                    ["description"] = "The case's result.",
                },
                ["note"] = McpToolContent.Property($"What was seen, at most {WalkService.MaxNoteLength} characters."),
                ["evidence"] = McpToolContent.Property(
                    "The full path of an existing file showing the result, such as a screenshot or a recording. The path is stored as given; the file is not copied."),
            },
            "name", "result");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            CaseOutcome outcome = await service.RecordCaseAsync(session.WorkstreamKey,
                McpToolContent.Text(arguments["name"]),
                McpToolContent.Text(arguments["result"]),
                McpToolContent.Text(arguments["note"]),
                McpToolContent.Text(arguments["evidence"]),
                cancellationToken).ConfigureAwait(false);

            if (outcome.Refusal is { } refusal)
            {
                return Refusal(refusal);
            }

            return McpToolContent.Result(new JsonObject
            {
                ["case"] = Describe(outcome.Case!),
                ["pass"] = Describe(outcome.Pass!),
            }.ToJsonString(Indented));
        }
    }

    private sealed class ListTool(WalkService service) : IMcpTool
    {
        public string Name => List;

        public JsonObject Descriptor => McpToolContent.Descriptor(List,
            "Lists the cases recorded in the current pass of this session's card, each with its result, note, evidence path and earlier results, "
            + "and the pass's counts. Outside a pack stage there is no pass.",
            new JsonObject());

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            CaseOutcome outcome = await service.CurrentPassAsync(session.WorkstreamKey, cancellationToken).ConfigureAwait(false);

            if (outcome.Refusal is { } refusal)
            {
                return Refusal(refusal);
            }

            JsonObject pass = Describe(outcome.Pass!);
            pass["cases"] = new JsonArray([.. outcome.Pass!.Cases.Select(item => (JsonNode?)Describe(item))]);

            return McpToolContent.Result(pass.ToJsonString(Indented));
        }
    }
}
