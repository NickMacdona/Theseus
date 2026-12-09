using System.Text.RegularExpressions;
using Theseus.Core.Features;
using Theseus.Core.Transcripts;

namespace Theseus.Core.AgentTime;

/// <summary>Why a sub-agent's time counts: the first tool call that wrote a file or ran a build or test.</summary>
/// <param name="Kind"><see cref="WroteFile"/> or <see cref="RanBuildOrTest"/>.</param>
/// <param name="Detail">The file written, or the command run.</param>
public sealed record CountedReason(string Kind, string Tool, string Detail, DateTimeOffset? AtUtc)
{
    public const string WroteFile = "wrote-file";

    public const string RanBuildOrTest = "ran-build-or-test";

    public string Describe() => Kind == WroteFile
        ? $"wrote a file: {Tool} {Detail}".TrimEnd()
        : $"ran a build or test: {Tool} `{Detail}`";
}

/// <summary>The settings, validated and compiled once at startup.</summary>
public sealed class AgentTimeRules
{
    public const string NotCountedReason = "only read: no file-writing tool call and no build or test command";

    private const int DetailLimit = 160;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    private readonly HashSet<string> _writeTools;
    private readonly HashSet<string> _shellTools;
    private readonly IReadOnlyList<Regex> _patterns;

    private AgentTimeRules(HashSet<string> writeTools, HashSet<string> shellTools, IReadOnlyList<Regex> patterns,
        TimeSpan silenceLimit, TimeSpan subAgentQuiet)
    {
        _writeTools = writeTools;
        _shellTools = shellTools;
        _patterns = patterns;
        SilenceLimit = silenceLimit;
        SubAgentQuiet = subAgentQuiet;
    }

    public static AgentTimeRules Default { get; } = Create(new TimeSettings(), "the built-in defaults");

    public TimeSpan SilenceLimit { get; }

    public TimeSpan SubAgentQuiet { get; }

    /// <param name="settingsPath">Named in the error, so the owner knows which file to correct.</param>
    /// <exception cref="FeatureSettingsException">A pattern is not a regular expression, a tool name is blank, or a limit is out of range.</exception>
    public static AgentTimeRules Create(TimeSettings settings, string settingsPath)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.WriteTools.Concat(settings.ShellTools).Any(string.IsNullOrWhiteSpace))
        {
            throw new FeatureSettingsException(settingsPath,
                $"The settings file {settingsPath} has a blank tool name in writeTools or shellTools.");
        }

        if (!(settings.SilenceLimitMinutes > 0) || !double.IsFinite(settings.SilenceLimitMinutes))
        {
            throw new FeatureSettingsException(settingsPath,
                $"The settings file {settingsPath} has silenceLimitMinutes {settings.SilenceLimitMinutes}; it must be greater than zero.");
        }

        if (!(settings.SubAgentQuietMinutes >= 0) || !double.IsFinite(settings.SubAgentQuietMinutes))
        {
            throw new FeatureSettingsException(settingsPath,
                $"The settings file {settingsPath} has subAgentQuietMinutes {settings.SubAgentQuietMinutes}; it must be zero or more.");
        }

        List<Regex> patterns = [];

        foreach (string pattern in settings.BuildTestPatterns)
        {
            try
            {
                patterns.Add(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout));
            }
            catch (ArgumentException exception)
            {
                throw new FeatureSettingsException(settingsPath,
                    $"The settings file {settingsPath} has a build or test pattern that is not a regular expression: '{pattern}'. {exception.Message}",
                    exception);
            }
        }

        return new AgentTimeRules(
            new HashSet<string>(settings.WriteTools, StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(settings.ShellTools, StringComparer.OrdinalIgnoreCase),
            patterns,
            TimeSpan.FromMinutes(settings.SilenceLimitMinutes),
            TimeSpan.FromMinutes(settings.SubAgentQuietMinutes));
    }

    /// <summary>The reason this call makes its sub-agent count, or null when it does not.</summary>
    public CountedReason? Qualifies(ToolCall call, DateTimeOffset? atUtc)
    {
        ArgumentNullException.ThrowIfNull(call);

        if (_writeTools.Contains(call.Name))
        {
            return new CountedReason(CountedReason.WroteFile, call.Name, Tail(call.FilePath ?? string.Empty), atUtc);
        }

        if (call.Command is { } command && _shellTools.Contains(call.Name) && _patterns.Any(pattern => Matches(pattern, command)))
        {
            return new CountedReason(CountedReason.RanBuildOrTest, call.Name, Shorten(command), atUtc);
        }

        return null;
    }

    // A pattern that runs out of time on one command has not matched it; the next command is tried afresh.
    private static bool Matches(Regex pattern, string command)
    {
        try
        {
            return pattern.IsMatch(command);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string Tail(string path) => path.Length <= DetailLimit ? path : "..." + path[^DetailLimit..];

    private static string Shorten(string command)
    {
        string firstLine = command.Split('\n', 2)[0].Trim();

        return firstLine.Length <= DetailLimit ? firstLine : firstLine[..DetailLimit] + "...";
    }
}
