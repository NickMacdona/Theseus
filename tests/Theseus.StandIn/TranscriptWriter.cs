using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.StandIn;

internal sealed class TranscriptWriter
{
    private readonly string _sessionId;
    private readonly string _cwd;
    private readonly string _model;
    private readonly string? _agentId;
    private string? _lastUuid;

    public TranscriptWriter(string path, string sessionId, string cwd, string model, string? agentId = null)
    {
        Path = path;
        _sessionId = sessionId;
        _cwd = cwd;
        _model = model;
        _agentId = agentId;
        _lastUuid = LastUuid(path);
    }

    public string Path { get; }

    public int Written { get; private set; }

    /// <summary>Copies every line of a parent transcript under a new session id, keeping each line's uuid.</summary>
    public static void Fork(string parentPath, string childPath, string childSessionId)
    {
        foreach (string text in File.ReadLines(parentPath))
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            JsonNode? node = JsonNode.Parse(text);
            if (node is JsonObject line && line.ContainsKey("sessionId"))
            {
                line["sessionId"] = childSessionId;
            }

            Jsonl.Append(childPath, node!);
        }
    }

    public void UserPrompt(string text, string promptId) =>
        Write(Line("user", new JsonObject { ["role"] = "user", ["content"] = text }, extra: line => line["promptId"] = promptId));

    public void UserMeta(string text) =>
        Write(Line("user", new JsonObject { ["role"] = "user", ["content"] = text }, extra: line => line["isMeta"] = true));

    public void ToolUse(string toolUseId, string name, JsonObject input) =>
        Write(Line("assistant", Assistant(new JsonObject
        {
            ["type"] = "tool_use",
            ["id"] = toolUseId,
            ["name"] = name,
            ["input"] = input.DeepClone(),
        }, "tool_use")));

    public void AssistantText(string text) =>
        Write(Line("assistant", Assistant(new JsonObject { ["type"] = "text", ["text"] = text }, "end_turn")));

    public void ToolResult(string toolUseId, string content, bool isError)
    {
        JsonObject block = new()
        {
            ["tool_use_id"] = toolUseId,
            ["type"] = "tool_result",
            ["content"] = content,
        };

        if (isError)
        {
            block["is_error"] = true;
        }

        Write(Line("user", new JsonObject { ["role"] = "user", ["content"] = new JsonArray(block) }));
    }

    public void HookContext(string hookEvent, string text) =>
        Write(Line("attachment", null, extra: line => line["attachment"] = new JsonObject
        {
            ["type"] = "hook_additional_context",
            ["content"] = new JsonArray(text),
            ["hookName"] = hookEvent,
            ["hookEvent"] = hookEvent,
        }));

    public void TurnDuration(long durationMs, int messageCount) =>
        Write(Line("system", null, extra: line =>
        {
            line["subtype"] = "turn_duration";
            line["durationMs"] = durationMs;
            line["messageCount"] = messageCount;
            line["isMeta"] = false;
        }));

    public void Compact(string trigger, long preTokens, long postTokens, string summary)
    {
        string? logicalParent = _lastUuid;
        _lastUuid = null;
        Write(Line("system", null, extra: line =>
        {
            line["subtype"] = "compact_boundary";
            line["logicalParentUuid"] = logicalParent;
            line["content"] = "Conversation compacted";
            line["level"] = "info";
            line["compactMetadata"] = new JsonObject
            {
                ["trigger"] = trigger,
                ["preTokens"] = preTokens,
                ["postTokens"] = postTokens,
            };
        }));
        Write(Line("user", new JsonObject { ["role"] = "user", ["content"] = summary }, extra: line =>
        {
            line["isCompactSummary"] = true;
            line["isVisibleInTranscriptOnly"] = true;
        }));
    }

    private JsonObject Assistant(JsonObject block, string stopReason) => new()
    {
        ["model"] = _model,
        ["id"] = "msg_standin_" + Jsonl.NewHex(20),
        ["type"] = "message",
        ["role"] = "assistant",
        ["content"] = new JsonArray(block),
        ["stop_reason"] = stopReason,
        ["usage"] = new JsonObject { ["input_tokens"] = 10, ["output_tokens"] = 5 },
    };

    private JsonObject Line(string type, JsonObject? message, Action<JsonObject>? extra = null)
    {
        JsonObject line = new()
        {
            ["parentUuid"] = _lastUuid,
            ["isSidechain"] = _agentId is not null,
        };

        if (_agentId is not null)
        {
            line["agentId"] = _agentId;
        }

        line["userType"] = "external";
        line["cwd"] = _cwd;
        line["sessionId"] = _sessionId;
        line["version"] = Program.Version;
        line["type"] = type;

        if (message is not null)
        {
            line["message"] = message;
        }

        extra?.Invoke(line);
        line["uuid"] = Guid.NewGuid().ToString("D");
        line["timestamp"] = Jsonl.Now();

        return line;
    }

    private void Write(JsonObject line)
    {
        Jsonl.Append(Path, line);
        _lastUuid = line["uuid"]!.GetValue<string>();
        Written++;
    }

    private static string? LastUuid(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        string? last = null;
        foreach (string text in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            try
            {
                if (JsonNode.Parse(text) is JsonObject line && line["uuid"] is JsonValue uuid && uuid.TryGetValue(out string? value))
                {
                    last = value;
                }
            }
            catch (JsonException)
            {
            }
        }

        return last;
    }
}
