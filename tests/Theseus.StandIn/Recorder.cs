using System.Text.Json.Nodes;

namespace Theseus.StandIn;

/// <summary>What the session saw, and every hook it ran, for tests to assert against.</summary>
internal sealed class Recorder(string receivedPath, string hooksPath)
{
    public void Received(string kind, JsonObject fields)
    {
        JsonObject line = new() { ["time"] = Jsonl.Now(), ["kind"] = kind };
        foreach (KeyValuePair<string, JsonNode?> field in fields)
        {
            line[field.Key] = field.Value?.DeepClone();
        }

        Jsonl.Append(receivedPath, line);
    }

    public void Hook(string hookEvent, JsonObject payload, HookOutcome outcome) =>
        Jsonl.Append(hooksPath, new JsonObject
        {
            ["time"] = Jsonl.Now(),
            ["event"] = hookEvent,
            ["command"] = outcome.Command,
            ["shell"] = outcome.Shell,
            ["exitCode"] = outcome.ExitCode,
            ["timedOut"] = outcome.TimedOut,
            ["stdout"] = outcome.StandardOutput,
            ["stderr"] = outcome.StandardError,
            ["payload"] = payload.DeepClone(),
        });
}
