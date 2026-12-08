namespace Theseus.Core.Launching;

/// <summary>One hook registered for a launch, in Claude Code's terms.</summary>
/// <param name="Event">The hook event, such as <c>PreToolUse</c>.</param>
/// <param name="Matcher">What the event is narrowed to, such as a tool name, or null for every occurrence.</param>
/// <param name="Command">The command line Claude Code runs. A path with spaces has to be quoted inside it.</param>
public sealed record LaunchHook(string Event, string? Matcher, string Command);
