using System.Text.Json;

namespace Theseus.Core.Mailbox;

/// <summary>
/// What the hook takes from its standard input. Claude Code sends a good deal more on every event;
/// only these are read, so a field added by a later build cannot break the parse.
/// </summary>
/// <param name="StopHookActive">Whether a stop hook already extended this turn. Delivering again inside it would loop.</param>
/// <param name="AgentId">Present when a sub-agent is running rather than the session itself.</param>
/// <param name="Source">On a session start, why it started.</param>
public sealed record HookInput(
    string? SessionId,
    string? HookEventName,
    bool StopHookActive,
    string? AgentId,
    string? Source)
{
    /// <summary>
    /// Null when the input cannot be understood. Read with a document rather than the serialiser:
    /// this runs after every tool call, and the serialiser's first use costs more than the rest of
    /// the hook put together.
    /// </summary>
    public static HookInput? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(text.TrimStart('\uFEFF', '\u200B'));
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new HookInput(
                Text(root, "session_id"),
                Text(root, "hook_event_name"),
                root.TryGetProperty("stop_hook_active", out JsonElement active) && active.ValueKind == JsonValueKind.True,
                Text(root, "agent_id"),
                Text(root, "source"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
