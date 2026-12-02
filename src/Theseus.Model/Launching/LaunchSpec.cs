namespace Theseus.Model.Launching;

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
    /// The <c>--settings</c> value: hooks for this session alone, such as the one that answers a
    /// Theseus tool call while Theseus is down. Null to add none.
    /// </summary>
    public string? Settings { get; init; }

    /// <summary>
    /// The prompt to open with if the shim has to remint this launch as a first run. A resume opens
    /// with one line, because its context is intact; a session reminted after that resume dies has
    /// no context at all and needs the full opening a fresh start would have had. Null means the
    /// same prompt serves both.
    /// </summary>
    public string? PromptIfReminted { get; init; }

    /// <summary>
    /// Environment variables set on the claude process, and only on it. Its hooks inherit them and its own commands
    /// cannot change them, which is how a role reaches the holdout guard (verifier-card AC 2; a hook was measured to
    /// see them on 2026-11-19). Empty for a card with no role, which then starts exactly as it always has.
    /// </summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Whether the session runs headless, in print mode with stream-json in and out, started and read by Theseus rather
    /// than a tab (Nigel, 2026-11-24). Its prompt is then written to stdin, not passed on the command line.
    /// </summary>
    public bool Headless { get; init; }

    /// <summary>
    /// Claude Code's own cost cap for a headless run, <c>--max-budget-usd</c>: the hard backstop behind Theseus's
    /// own limits, since cost is only known at the end of a turn. Null for none.
    /// </summary>
    public decimal? MaxBudgetUsd { get; init; }
}
