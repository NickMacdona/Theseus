using Theseus.Core.Launching;

namespace Theseus.Core.Terminal;

/// <summary>
/// Builds the argument vector handed to <c>claude.exe</c>. The ordering is load-bearing:
/// <c>--add-dir</c> is variadic, so anything placed after it is swallowed as another directory,
/// which is why the positional prompt must come first.
/// </summary>
public static class ClaudeArgumentBuilder
{
    /// <summary>Builds the argument vector for a session launch.</summary>
    public static IReadOnlyList<string> Build(LaunchSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        List<string> argv = Identity(spec);

        argv.AddRange(spec.ExtraArguments);

        if (!string.IsNullOrWhiteSpace(spec.SettingsPath))
        {
            argv.Add("--settings");
            argv.Add(spec.SettingsPath);
        }

        if (!string.IsNullOrWhiteSpace(spec.SessionName))
        {
            argv.Add("-n");
            argv.Add(spec.SessionName);
        }

        if (!string.IsNullOrWhiteSpace(spec.Prompt))
        {
            argv.Add(spec.Prompt);
        }

        if (spec.AddDirectories.Count > 0)
        {
            argv.Add("--add-dir");
            argv.AddRange(spec.AddDirectories);
        }

        // Last, because --mcp-config is variadic too. Anything after it would be read as another
        // configuration, and it ends the list of directories before it by being a flag. The session's
        // time tools are allowed alongside it, so no session stops to ask about them.
        if (!string.IsNullOrWhiteSpace(spec.McpConfig))
        {
            if (!string.IsNullOrWhiteSpace(spec.AllowedTools))
            {
                argv.Add("--allowedTools");
                argv.Add(spec.AllowedTools);
            }

            argv.Add("--mcp-config");
            argv.Add(spec.McpConfig);
        }

        return argv;
    }

    /// <summary>
    /// A fork resumes its parent and is told the identifier to run under, which Claude Code honours
    /// when all three flags are given together.
    /// </summary>
    private static List<string> Identity(LaunchSpec spec)
    {
        if (string.IsNullOrWhiteSpace(spec.ForkFromSessionId))
        {
            return [spec.Mode == LaunchMode.Resume ? "--resume" : "--session-id", spec.SessionId];
        }

        if (spec.Mode == LaunchMode.Resume)
        {
            throw new ArgumentException(
                $"A launch cannot both resume {spec.SessionId} and fork {spec.ForkFromSessionId}: a fork runs under a new identifier.",
                nameof(spec));
        }

        return ["--resume", spec.ForkFromSessionId, "--fork-session", "--session-id", spec.SessionId];
    }
}
