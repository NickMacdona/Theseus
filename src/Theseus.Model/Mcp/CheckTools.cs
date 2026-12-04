using System.Text.Json.Nodes;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Model.Mcp;

/// <summary>
/// record_review and record_tests: how a coding step's Review and Tests cards record their half of a pass. Only those
/// cards may call them, each its own. Once both halves of a pass are in, the pass is written to the step's
/// <c>checks.jsonl</c> and <see cref="PassFinished"/> is told the building card.
/// </summary>
public sealed class CheckTools
{
    /// <summary>The reviewer's tool.</summary>
    public const string RecordReview = "record_review";

    /// <summary>The tester's tool.</summary>
    public const string RecordTests = "record_tests";

    private readonly Func<string, Workstream?> _cardOf;
    private readonly Func<string, CheckStepFacts?> _stepOf;
    private readonly Func<string, StepCheckRecords> _records;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Creates the tools.</summary>
    /// <param name="cardOf">A card by its key, or null.</param>
    /// <param name="stepOf">A building card's step, by its key, or null when it is not a coding step in a project.</param>
    /// <param name="records">A step's check records, by its folder.</param>
    /// <param name="clock">The time now.</param>
    public CheckTools(Func<string, Workstream?> cardOf, Func<string, CheckStepFacts?> stepOf, Func<string, StepCheckRecords> records,
        Func<DateTimeOffset> clock)
    {
        _cardOf = cardOf;
        _stepOf = stepOf;
        _records = records;
        _clock = clock;
    }

    /// <summary>The tools' names.</summary>
    public IReadOnlyList<string> Names { get; } = [RecordReview, RecordTests];

    /// <summary>Told the building card's key when a pass of its step has both halves in, on the thread that recorded it.</summary>
    public event Action<string>? PassFinished;

    /// <summary>Runs one of the tools for a session.</summary>
    public ProjectToolOutcome Call(string name, McpSession session, JsonObject arguments)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(arguments);

        WorkstreamRole wanted = name == RecordReview ? WorkstreamRole.Reviewer : WorkstreamRole.Tester;

        if (_cardOf(session.WorkstreamKey) is not { } card || card.Role != wanted || card.ChecksFor is not { } builder)
        {
            return ProjectToolOutcome.Refused($"Only a coding step's {(wanted == WorkstreamRole.Reviewer ? "Review" : "Tests")} card records this.");
        }

        if (_stepOf(builder) is not { } step)
        {
            return ProjectToolOutcome.Refused("The step this card checks is not a coding step in a project that reads, so there is nowhere to record it.");
        }

        string commit = Text(arguments, "commit") ?? string.Empty;

        if (commit.Length == 0)
        {
            return ProjectToolOutcome.Refused("Give the commit you checked (git rev-parse HEAD).");
        }

        StepCheckRecords records = _records(step.RecordsFolder);
        int pass = records.Read().Current?.Pass ?? records.Read().NextPass;
        CheckPass? finished = name == RecordReview
            ? records.Review(Review(card.Key, commit, pass, arguments))
            : records.Tests(Tests(card.Key, commit, arguments));

        TheseusLog.Information("{Tool}: {Card} recorded pass {Pass} of {Step}", name, card.Key, pass, step.Slug);

        if (finished is null)
        {
            return new ProjectToolOutcome($"Recorded your half of pass {pass}. Nothing more is needed: stop now.");
        }

        PassFinished?.Invoke(builder);

        return new ProjectToolOutcome($"Recorded. Pass {pass} is complete, and {step.Title} is told the result. Stop now.");
    }

    private ReviewHalf Review(string card, string commit, int pass, JsonObject arguments)
    {
        List<CheckFinding> findings = [];

        foreach (JsonObject finding in (arguments["findings"] as JsonArray ?? []).OfType<JsonObject>())
        {
            string text = Text(finding, "text") ?? string.Empty;

            if (text.Length > 0)
            {
                FindingKind kind = Enum.TryParse(Text(finding, "kind"), ignoreCase: true, out FindingKind parsed) ? parsed : FindingKind.Other;
                findings.Add(new CheckFinding($"{pass}.{findings.Count + 1}", kind, text));
            }
        }

        return new ReviewHalf(card, commit, findings, Strings(arguments["fixed"]), Text(arguments, "comments") ?? string.Empty, _clock());
    }

    private TestsHalf Tests(string card, string commit, JsonObject arguments)
    {
        List<ScenarioVerdict> scenarios = [];

        foreach (JsonObject scenario in (arguments["scenarios"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (Text(scenario, "name") is { Length: > 0 } scenarioName)
            {
                bool passed = scenario["passed"] is JsonValue value && value.TryGetValue(out bool flag) && flag;
                scenarios.Add(new ScenarioVerdict(scenarioName, passed, FirstLine(Text(scenario, "reason") ?? string.Empty)));
            }
        }

        return new TestsHalf(card, commit, Number(arguments, "run"), Number(arguments, "failed"), Text(arguments, "failures") ?? string.Empty,
            scenarios, _clock());
    }

    private static string? Text(JsonObject arguments, string name) =>
        arguments[name] is JsonValue value && value.TryGetValue(out string? text) ? text.Trim() : null;

    private static int Number(JsonObject arguments, string name) => arguments[name] switch
    {
        JsonValue value when value.TryGetValue(out int number) => Math.Max(0, number),
        JsonValue value when value.TryGetValue(out string? text) && int.TryParse(text, out int parsed) => Math.Max(0, parsed),
        _ => 0,
    };

    private static List<string> Strings(JsonNode? node) =>
        [.. (node as JsonArray ?? []).OfType<JsonValue>().Select(value => value.TryGetValue(out string? text) ? text.Trim() : null).OfType<string>()];

    private static string FirstLine(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? string.Empty;
}
