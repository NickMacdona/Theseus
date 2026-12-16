namespace Theseus.Core.Abstractions;

/// <summary>
/// Every folder and file Theseus reads or writes on disk, derived from two roots: its own data
/// folder and Claude Code's home. Built once in the composition root and handed to whatever needs a
/// path; nothing else works a location out for itself.
/// </summary>
public sealed record TheseusPaths(string DataDirectory, string ClaudeHome)
{
    public const string DataVariable = "THESEUS_DATA";

    public const string ClaudeHomeVariable = "THESEUS_CLAUDE_HOME";

    public TheseusPathOrigin DataDirectoryOrigin { get; init; } = TheseusPathOrigin.Given;

    public TheseusPathOrigin ClaudeHomeOrigin { get; init; } = TheseusPathOrigin.Given;

    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public string BoardFile => Path.Combine(DataDirectory, "board.json");

    public string RunsFile => Path.Combine(DataDirectory, "runs.jsonl");

    public string AttentionFile => Path.Combine(DataDirectory, "attention.jsonl");

    public string WorkFile => Path.Combine(DataDirectory, "work.jsonl");

    public string LauncherDirectory => Path.Combine(DataDirectory, "launcher");

    /// <summary>
    /// Shared with the stop hook, which runs inside Claude Code sessions and builds its own paths
    /// from the environment: both sides only agree when they see the same variables.
    /// </summary>
    public string StopRequestsDirectory => Path.Combine(DataDirectory, "stop-requests");

    public string WorkstreamsDirectory => Path.Combine(DataDirectory, "workstreams");

    public string MailboxRoot => Path.Combine(DataDirectory, "mailbox");

    /// <summary>Read by the hook to find a session's card when the launch did not put it in the environment.</summary>
    public string SessionIndexDirectory => Path.Combine(DataDirectory, "session-index");

    /// <summary>Written by the hook on every session start, so the board learns the identifier a session really runs under.</summary>
    public string SessionsSeenDirectory => Path.Combine(DataDirectory, "sessions-seen");

    public string LaunchSettingsDirectory => Path.Combine(DataDirectory, "launch-settings");

    public string TranscriptOffsetsFile => Path.Combine(DataDirectory, "transcript-offsets.json");

    public string HookErrorLogFile => Path.Combine(LogsDirectory, "hook-errors.log");

    public string CardsRoot => Path.Combine(DataDirectory, "cards");

    public string FeaturesDirectory => Path.Combine(DataDirectory, "features");

    /// <summary>Which things waiting on the owner have been announced outside the window.</summary>
    public string InboxAnnouncedFile => Path.Combine(DataDirectory, "inbox-announced.json");

    /// <summary>The machine's own record of when it slept, read by more than one feature.</summary>
    public string PowerDirectory => Path.Combine(DataDirectory, "power");

    public string SessionsDirectory => Path.Combine(ClaudeHome, "sessions");

    public string ProjectsDirectory => Path.Combine(ClaudeHome, "projects");

    public string TasksDirectory => Path.Combine(ClaudeHome, "tasks");

    public string ClaudeSettingsFile => Path.Combine(ClaudeHome, "settings.json");

    public string CredentialsFile => Path.Combine(ClaudeHome, ".credentials.json");

    /// <summary>Claude Code keeps this file beside its home folder, not inside it.</summary>
    public string ClaudeConfigFile =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(ClaudeHome)) ?? ClaudeHome, ".claude.json");

    public static TheseusPaths FromEnvironment() => FromEnvironment(Environment.GetEnvironmentVariable);

    /// <exception cref="InvalidOperationException">A variable is set to something other than a full path.</exception>
    public static TheseusPaths FromEnvironment(Func<string, string?> variable)
    {
        ArgumentNullException.ThrowIfNull(variable);

        (string data, TheseusPathOrigin dataOrigin) = Choose(variable, DataVariable,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Theseus"));
        (string claudeHome, TheseusPathOrigin claudeHomeOrigin) = Choose(variable, ClaudeHomeVariable,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"));

        return new TheseusPaths(data, claudeHome)
        {
            DataDirectoryOrigin = dataOrigin,
            ClaudeHomeOrigin = claudeHomeOrigin,
        };
    }

    private static (string Path, TheseusPathOrigin Origin) Choose(
        Func<string, string?> variable, string name, string fallback)
    {
        string? value = variable(name);

        if (string.IsNullOrEmpty(value))
        {
            return (fallback, TheseusPathOrigin.Default);
        }

        if (!Path.IsPathFullyQualified(value))
        {
            throw new InvalidOperationException(
                $"The environment variable {name} is set to '{value}', which is not a full path. Set it to a rooted folder such as C:\\Data\\Theseus, or remove it to use the default.");
        }

        return (value, TheseusPathOrigin.Environment);
    }
}
