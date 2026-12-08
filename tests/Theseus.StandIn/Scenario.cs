using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Theseus.StandIn;

internal sealed class ScenarioException(string message) : Exception(message);

internal sealed class Scenario
{
    public const string Variable = "THESEUS_STANDIN_SCENARIO";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public int PollMs { get; init; } = 20;

    public int ToolMs { get; init; } = 10;

    public int HookTimeoutMs { get; init; } = 60_000;

    public int MaxStopBlocks { get; init; } = 10;

    public List<ScenarioStep> Steps { get; init; } = [];

    public static Scenario Default() => new() { Steps = [new ScenarioStep { Type = "turn" }] };

    public static Scenario FromEnvironment()
    {
        string? path = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrEmpty(path))
        {
            return Default();
        }

        if (!File.Exists(path))
        {
            throw new ScenarioException($"{Variable} names '{path}', which does not exist.");
        }

        Scenario scenario;
        try
        {
            scenario = JsonSerializer.Deserialize<Scenario>(File.ReadAllText(path), Options)
                ?? throw new ScenarioException($"The scenario '{path}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new ScenarioException($"The scenario '{path}' is not valid: {exception.Message}");
        }

        scenario.Validate();

        return scenario;
    }

    private void Validate()
    {
        if (PollMs <= 0 || ToolMs < 0 || HookTimeoutMs <= 0 || MaxStopBlocks < 0)
        {
            throw new ScenarioException("pollMs and hookTimeoutMs must be positive; toolMs and maxStopBlocks must not be negative.");
        }

        for (int index = 0; index < Steps.Count; index++)
        {
            ScenarioStep step = Steps[index];
            string where = $"step {index} ({step.Type})";
            switch (step.Type)
            {
                case "turn":
                case "wait-idle":
                case "wait-user":
                case "compact":
                case "exit":
                    break;
                case "call-tool-server":
                    if (string.IsNullOrWhiteSpace(step.Name))
                    {
                        throw new ScenarioException($"{where} needs the tool's name.");
                    }

                    break;
                case "sub-agent":
                    if (string.IsNullOrWhiteSpace(step.AgentType))
                    {
                        throw new ScenarioException($"{where} needs an agentType.");
                    }

                    break;
                default:
                    throw new ScenarioException(
                        $"{where} is not a known step type. Use turn, wait-idle, wait-user, call-tool-server, sub-agent, compact or exit.");
            }

            foreach (ScenarioTool tool in (step.Tools ?? []).Concat(step.AfterStopBlock ?? []))
            {
                if (string.IsNullOrWhiteSpace(tool.Name))
                {
                    throw new ScenarioException($"{where} has a tool call without a name.");
                }
            }
        }
    }
}

internal sealed class ScenarioStep
{
    public string Type { get; init; } = string.Empty;

    public string? Text { get; init; }

    public List<ScenarioTool>? Tools { get; init; }

    public List<ScenarioTool>? AfterStopBlock { get; init; }

    public string? Server { get; init; }

    public string? Name { get; init; }

    public JsonObject? Arguments { get; init; }

    public string? AgentType { get; init; }

    public string? Description { get; init; }

    public bool WritesFiles { get; init; }

    public string? Trigger { get; init; }

    public int Code { get; init; }

    public bool LeaveRegistry { get; init; }
}

internal sealed class ScenarioTool
{
    public string Name { get; init; } = string.Empty;

    public JsonObject? Input { get; init; }

    public int? DurationMs { get; init; }

    public string? Result { get; init; }

    public bool IsError { get; init; }

    public bool HoldUntilRelease { get; init; }
}
