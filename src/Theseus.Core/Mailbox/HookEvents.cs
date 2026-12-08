namespace Theseus.Core.Mailbox;

/// <summary>The Claude Code hook events the board's hook is registered on, by the names Claude Code gives them.</summary>
public static class HookEvents
{
    public const string Stop = "Stop";

    public const string SubagentStop = "SubagentStop";

    public const string UserPromptSubmit = "UserPromptSubmit";

    public const string PostToolUse = "PostToolUse";

    public const string SessionStart = "SessionStart";
}
