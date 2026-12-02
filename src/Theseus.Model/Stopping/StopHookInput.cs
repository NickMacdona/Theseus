using System.Text.Json;
using System.Text.Json.Serialization;
using Theseus.Model.Persistence;

namespace Theseus.Model.Stopping;

/// <summary>
/// What the hook reads from its standard input. Claude Code sends a good deal more; only these are
/// taken, so a field added in a later build cannot break the parse.
/// </summary>
/// <param name="SessionId">The session the hook is running inside.</param>
/// <param name="HookEventName">Which event fired, echoed back in the reply.</param>
/// <param name="StopHookActive">
/// Whether this turn was already extended by a stop hook. Delivering again inside a turn the hook
/// itself caused would be a loop.
/// </param>
/// <param name="AgentId">
/// Present when a subagent is running rather than the session itself. A subagent is not the session
/// the user asked to stop, and telling one to write a handoff and exit would end the wrong thing.
/// </param>
/// <param name="TranscriptPath">The session's transcript, read at the end of a turn for a question asked in prose (1.6).</param>
/// <param name="LastAssistantMessage">
/// The turn's final text, where the running Claude Code sends it on Stop. Preferred over the transcript, which may not
/// hold that text yet when the hook runs; absent from older builds, which leaves the transcript.
/// </param>
/// <param name="NotificationType">On a Notification event, its kind: "permission_prompt", "idle_prompt" and others (1.6).</param>
/// <param name="Message">On a Notification event, what Claude Code says: "Claude needs your permission to use Bash".</param>
/// <param name="Prompt">On a UserPromptSubmit event, what was typed: one of Theseus's own markers is not the owner.</param>
public sealed record StopHookInput(
    [property: JsonPropertyName("session_id")] string? SessionId,
    [property: JsonPropertyName("hook_event_name")] string? HookEventName,
    [property: JsonPropertyName("stop_hook_active")] bool StopHookActive = false,
    [property: JsonPropertyName("agent_id")] string? AgentId = null,
    [property: JsonPropertyName("transcript_path")] string? TranscriptPath = null,
    [property: JsonPropertyName("last_assistant_message")] string? LastAssistantMessage = null,
    [property: JsonPropertyName("notification_type")] string? NotificationType = null,
    [property: JsonPropertyName("message")] string? Message = null,
    [property: JsonPropertyName("prompt")] string? Prompt = null)
{
    /// <summary>
    /// Reads what arrived on standard input, or nothing when it cannot be understood.
    ///
    /// A byte-order mark is tolerated. Nothing in the contract puts one there, but the hook reads
    /// from outside itself and a mark is exactly the sort of thing that turns up: refusing one costs
    /// a silent hook that does nothing and says nothing about why, which has already wasted a
    /// session once.
    /// </summary>
    public static StopHookInput? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<StopHookInput>(text.TrimStart('﻿', '​').Trim(), TheseusJson.Compact);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
