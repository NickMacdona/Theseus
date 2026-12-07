namespace Theseus.Model.Method;

/// <summary>Something the method's hooks run.</summary>
/// <param name="When">When it runs, in Claude Code's name for the moment, such as <c>SessionStart</c>.</param>
/// <param name="Matcher">Which tools it runs for, for a tool hook; null for every moment of its kind.</param>
/// <param name="Script">The script it runs, under the plugin's folder.</param>
/// <param name="Arguments">What it is given after the script.</param>
/// <param name="Blocks">Whether a failure of it stops the tool call.</param>
public sealed record HookEntry(string When, string? Matcher, string Script, string Arguments, bool Blocks)
{
    /// <summary>When it runs, in plain words.</summary>
    public string WhenWords => When switch
    {
        "SessionStart" => "At the start of every session",
        "PreToolUse" => Matcher is null or "*" ? "Before every tool call" : $"Before every call of {Matcher}",
        "PostToolUse" => Matcher is null or "*" ? "After every tool call" : $"After every call of {Matcher}",
        "Stop" => "When a session stops",
        "UserPromptSubmit" => "When the user sends a message",
        _ => $"At Claude Code's {When} moment",
    };
}
