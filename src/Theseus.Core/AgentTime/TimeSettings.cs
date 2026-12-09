namespace Theseus.Core.AgentTime;

/// <summary>
/// The Time feature's settings file, <c>features/time.json</c>. A sub-agent's time counts in
/// addition to its parent's once it calls one of <see cref="WriteTools"/>, or one of
/// <see cref="ShellTools"/> with a command matching one of <see cref="BuildTestPatterns"/>.
/// </summary>
public sealed class TimeSettings
{
    public const string Feature = "time";

    public List<string> WriteTools { get; set; } = ["Write", "Edit", "MultiEdit", "NotebookEdit"];

    public List<string> ShellTools { get; set; } = ["Bash", "PowerShell"];

    /// <summary>Regular expressions, matched anywhere in a shell command, ignoring case.</summary>
    public List<string> BuildTestPatterns { get; set; } =
    [
        @"\bdotnet\s+(build|test|publish)\b",
        @"\bnpm\s+(test|run\s+(build|test))\b",
        @"\b(pnpm|yarn)\s+(run\s+)?(build|test)\b",
        @"\bpytest\b",
        @"\bcargo\s+(build|test)\b",
        @"\bgo\s+(build|test)\b",
        @"(^|[;&|(]\s*)make(\s|$)",
        @"\bmsbuild\b",
        @"\b(vitest|jest)\b",
        @"\bplaywright\s+test\b",
    ];

    /// <summary>A silence between two consecutive lines of one transcript longer than this counts as this much, and the figure is flagged.</summary>
    public double LongGapHours { get; set; } = 4;

    /// <summary>An unfinished sub-agent is taken to be running, and timed up to now, only while its last line is younger than this.</summary>
    public double SubAgentQuietMinutes { get; set; } = 10;
}
