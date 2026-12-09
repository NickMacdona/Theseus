namespace Theseus.Core.Launching;

/// <summary>
/// What travels down the launch pipe to the shim. Nothing here ever reaches a command line the
/// terminal parses, which is why titles, prompts and paths need no escaping on this path.
/// </summary>
/// <param name="SessionId">The session identifier the tab runs under.</param>
/// <param name="Mode">Whether this is a first run or a resume.</param>
/// <param name="ClaudeExecutablePath">The resolved path to the Claude Code executable.</param>
/// <param name="WorkingDirectory">The directory the session starts in.</param>
/// <param name="SessionName">The display name given to Claude Code with <c>-n</c>.</param>
/// <param name="Prompt">The opening prompt.</param>
/// <param name="AddDirectories">Extra directories added to the session's scope.</param>
public sealed record LaunchSpec(
    string SessionId,
    LaunchMode Mode,
    string ClaudeExecutablePath,
    string WorkingDirectory,
    string SessionName,
    string Prompt,
    IReadOnlyList<string> AddDirectories)
{
    /// <summary>
    /// The <c>--mcp-config</c> value that connects the session to Theseus's session time server, or
    /// null when the server is not running and the session should start without it.
    /// </summary>
    public string? McpConfig { get; init; }

    /// <summary>
    /// The <c>--allowedTools</c> value passed beside <see cref="McpConfig"/>: the tool server's tools
    /// the session may use without being asked. Null passes no such flag.
    /// </summary>
    public string? AllowedTools { get; init; }

    /// <summary>
    /// The prompt to open with if the shim has to remint this launch as a first run. A resume opens
    /// with one line, because its context is intact; a session reminted after that resume dies has
    /// no context at all and needs the full opening a fresh start would have had. Null means the
    /// same prompt serves both.
    /// </summary>
    public string? PromptIfReminted { get; init; }

    /// <summary>A settings file given to Claude Code with <c>--settings</c>. Its hooks are added to the user's own.</summary>
    public string? SettingsPath { get; init; }

    /// <summary>Variables set on the Claude Code process, and so visible to every hook it runs.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = NoVariables;

    /// <summary>
    /// The session this launch forks. The new session starts with that one's conversation, under
    /// <see cref="SessionId"/>, and has to start in that session's working directory to find it.
    /// </summary>
    public string? ForkFromSessionId { get; init; }

    /// <summary>When set, the launcher starts this instead of Claude Code.</summary>
    public LaunchWrapper? Wrapper { get; init; }

    /// <summary>
    /// Flags passed to Claude Code as they are, such as <c>-p</c> or <c>--model</c>. They go straight
    /// after the session identity, ahead of every variadic flag, so none of them is swallowed.
    /// </summary>
    public IReadOnlyList<string> ExtraArguments { get; init; } = [];

    private static readonly IReadOnlyDictionary<string, string> NoVariables =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
}
