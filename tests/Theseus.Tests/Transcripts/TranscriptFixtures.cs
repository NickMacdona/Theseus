namespace Theseus.Tests.Transcripts;

/// <summary>
/// Synthetic transcript lines, one per shape the follower has to understand. Every id, path and
/// text here is invented.
/// </summary>
internal static class TranscriptFixtures
{
    public const string SessionId = "0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0";

    public const string OtherSessionId = "9a9b9c9d-8e8f-4071-9263-544536271809";

    public const string AgentId = "a1b2c3d4e5f6a7b8c";

    public const string ProjectFolder = "C--work-sample-repo";

    public const string Bookkeeping =
        """{"type":"permission-mode","permissionMode":"default","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0"}""";

    public const string UserPrompt =
        """{"parentUuid":null,"isSidechain":false,"type":"user","message":{"role":"user","content":"Card context [board:card-42] follows. Rename the widget."},"uuid":"u-0001","timestamp":"2026-01-02T03:04:05.678Z","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0","cwd":"C:\\work\\sample","gitBranch":"feature/widgets","version":"9.9.9"}""";

    public const string AssistantToolCalls =
        """{"parentUuid":"u-0001","isSidechain":false,"type":"assistant","message":{"model":"model-large-1","id":"msg-1","type":"message","role":"assistant","content":[{"type":"thinking","thinking":"plan","signature":"sig"},{"type":"text","text":"Reading first."},{"type":"tool_use","id":"tool-read-1","name":"Read","input":{"file_path":"C:\\work\\sample\\widget.cs"}},{"type":"tool_use","id":"tool-bash-1","name":"Bash","input":{"command":"dotnet build","description":"Build"}},{"type":"tool_use","id":"tool-nb-1","name":"NotebookEdit","input":{"notebook_path":"C:\\work\\sample\\notes.ipynb","new_source":"x"}},{"type":"tool_use","id":"tool-grep-1","name":"Grep","input":{"pattern":"Widget"}}],"stop_reason":"tool_use","usage":{"input_tokens":10,"output_tokens":20}},"uuid":"a-0001","timestamp":"2026-01-02T03:04:06.000Z","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0","cwd":"C:\\work\\sample","gitBranch":"feature/widgets","version":"9.9.9"}""";

    public const string ToolResults =
        """{"parentUuid":"a-0001","isSidechain":false,"type":"user","message":{"role":"user","content":[{"tool_use_id":"tool-read-1","type":"tool_result","content":"class Widget {}"},{"tool_use_id":"tool-bash-1","type":"tool_result","content":"Build failed","is_error":true}]},"uuid":"u-0002","timestamp":"2026-01-02T03:04:07.000Z","toolUseResult":{"stdout":"","stderr":"Build failed"},"sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0"}""";

    public const string TurnDuration =
        """{"parentUuid":"u-0002","isSidechain":false,"type":"system","subtype":"turn_duration","durationMs":4321,"messageCount":4,"uuid":"s-0001","timestamp":"2026-01-02T03:04:08.000Z","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0","isMeta":false}""";

    public const string CompactBoundary =
        """{"parentUuid":null,"logicalParentUuid":"s-0001","isSidechain":false,"type":"system","subtype":"compact_boundary","content":"Conversation compacted","compactMetadata":{"trigger":"auto","preTokens":150000,"postTokens":9000},"uuid":"s-0002","timestamp":"2026-01-02T04:00:00.000Z","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0","level":"info"}""";

    public const string CompactSummary =
        """{"parentUuid":"s-0002","isSidechain":false,"type":"user","message":{"role":"user","content":"Summary of the conversation so far."},"isCompactSummary":true,"isVisibleInTranscriptOnly":true,"uuid":"u-0003","timestamp":"2026-01-02T04:00:01.000Z","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0"}""";

    public const string UnknownType =
        """{"type":"some-future-record","payload":{"nested":[1,2,3]},"sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0"}""";

    public const string Malformed = """{"type":"user","message":{"content":"cut off""";

    public const string IncompleteTail = """{"type":"user","uuid":"u-0004","message":{"content":"still be""";

    public const string IncompleteTailCompletion = """ing written"},"sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0"}""";

    public const string SubAgentLine =
        """{"parentUuid":null,"isSidechain":true,"agentId":"a1b2c3d4e5f6a7b8c","type":"assistant","message":{"model":"model-small-1","role":"assistant","content":[{"type":"tool_use","id":"tool-sub-1","name":"Glob","input":{"pattern":"**/*.cs"}}]},"uuid":"sa-0001","timestamp":"2026-01-02T03:05:00.000Z","sessionId":"0f0e0d0c-1b1a-4928-8776-a5a4a3a2a1a0"}""";

    public const string SubAgentMetaRunning =
        """{"agentType":"Explore","description":"Find the widget tests","toolUseId":"tool-task-1","isBuiltIn":true,"spawnDepth":1}""";

    public const string SubAgentMetaFinished =
        """{"agentType":"Explore","description":"Find the widget tests","toolUseId":"tool-task-1","isBuiltIn":true,"spawnDepth":1,"finished":true}""";

    /// <summary>Every complete shape, each ending in a newline, then a line still being written.</summary>
    public static string FullTranscript() =>
        Lines(Bookkeeping, UserPrompt, AssistantToolCalls, ToolResults, TurnDuration, CompactBoundary, CompactSummary,
            UnknownType, Malformed) + IncompleteTail;

    public static string Lines(params string[] lines) => string.Concat(lines.Select(line => line + "\n"));
}
