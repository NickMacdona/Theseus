using Theseus.Core.Abstractions;
using Theseus.Core.Liveness;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.Liveness;

internal sealed class ManualClock(DateTimeOffset start) : ISystemClock
{
    public DateTimeOffset UtcNow { get; set; } = start;

    public void Advance(TimeSpan by) => UtcNow += by;
}

internal sealed class FakePower : IPowerNotifications
{
    public event EventHandler<PowerTransition>? Changed;

    public void Raise(PowerTransition transition) => Changed?.Invoke(this, transition);
}

/// <summary>Synthetic transcript lines, shaped like the ones Claude Code writes.</summary>
internal static class Lines
{
    public static readonly DateTimeOffset T0 = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    public const string SessionId = "11111111-2222-4333-8444-555555555555";

    public const string AgentId = "a0123456789abcdef";

    public static TranscriptSource Main { get; } = new(SessionId, null, @"<root>\projects\sample\session.jsonl");

    public static TranscriptSource Agent(string agentId = AgentId) =>
        new(SessionId, agentId, $@"<root>\projects\sample\session\subagents\agent-{agentId}.jsonl");

    public static TranscriptLine Text(DateTimeOffset at, string? uuid = null) => Parse(
        $$$"""{"type":"assistant","uuid":"{{{uuid ?? Guid.NewGuid().ToString()}}}","timestamp":"{{{Iso(at)}}}","message":{"role":"assistant","content":[{"type":"text","text":"Working."}]}}""");

    public static TranscriptLine ToolUse(DateTimeOffset at, string id, string name, string? uuid = null) => Parse(
        $$$"""{"type":"assistant","uuid":"{{{uuid ?? Guid.NewGuid().ToString()}}}","timestamp":"{{{Iso(at)}}}","message":{"role":"assistant","content":[{"type":"tool_use","id":"{{{id}}}","name":"{{{name}}}","input":{"command":"make"}}]}}""");

    public static TranscriptLine ToolResult(DateTimeOffset at, string id, string? uuid = null) => Parse(
        $$$"""{"type":"user","uuid":"{{{uuid ?? Guid.NewGuid().ToString()}}}","timestamp":"{{{Iso(at)}}}","message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"{{{id}}}","content":"ok"}]}}""");

    public static TranscriptLine TurnEnd(DateTimeOffset at) => Parse(
        $$$"""{"type":"system","subtype":"turn_duration","uuid":"{{{Guid.NewGuid()}}}","timestamp":"{{{Iso(at)}}}","durationMs":1000}""");

    public static SubAgentMeta Meta(bool finished, string agentId = AgentId) =>
        new(agentId, "Explore", "Find things", "toolu_task", finished);

    public static LivenessSettings Settings { get; } = new()
    {
        QuietBetweenToolCalls = TimeSpan.FromMinutes(10),
        QuietDuringToolCall = TimeSpan.FromMinutes(30),
        GoneAfter = TimeSpan.FromHours(2),
        SubAgentRetention = TimeSpan.FromHours(1),
        GapTickInterval = TimeSpan.FromSeconds(15),
        GapTolerance = TimeSpan.FromSeconds(60),
    };

    public static string TempFolder(string name)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"theseus-liveness-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        return folder;
    }

    private static TranscriptLine Parse(string json) =>
        TranscriptLine.TryParse(json) ?? throw new InvalidOperationException($"Not a transcript line: {json}");

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("O");
}
