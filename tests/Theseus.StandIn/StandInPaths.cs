using System.Text.RegularExpressions;

namespace Theseus.StandIn;

internal sealed partial class StandInPaths
{
    public const string HomeVariable = "THESEUS_CLAUDE_HOME";

    public StandInPaths(string home, string workingDirectory)
    {
        Home = home;
        WorkingDirectory = workingDirectory;
        ProjectDirectory = Path.Combine(home, "projects", ProjectFolderName(workingDirectory));
    }

    public string Home { get; }

    public string WorkingDirectory { get; }

    public string ProjectDirectory { get; }

    public string SessionsDirectory => Path.Combine(Home, "sessions");

    public string UserSettingsFile => Path.Combine(Home, "settings.json");

    public string StandInDirectory => Path.Combine(Home, "standin");

    public string RegistryFile(int pid) => Path.Combine(SessionsDirectory, $"{pid}.json");

    public string Transcript(string sessionId) => Path.Combine(ProjectDirectory, sessionId + ".jsonl");

    public string SubAgentsDirectory(string sessionId) => Path.Combine(ProjectDirectory, sessionId, "subagents");

    public string Received(string sessionId) => Path.Combine(StandInDirectory, sessionId + ".received.jsonl");

    public string Hooks(string sessionId) => Path.Combine(StandInDirectory, sessionId + ".hooks.jsonl");

    public string Input(string sessionId) => Path.Combine(StandInDirectory, sessionId + ".input.jsonl");

    /// <summary>Every character that is not an ASCII letter or digit becomes a dash, as Claude Code names its project folders.</summary>
    public static string ProjectFolderName(string workingDirectory) => NotAlphanumeric().Replace(workingDirectory, "-");

    public static string HomeFromEnvironment()
    {
        string? home = Environment.GetEnvironmentVariable(HomeVariable);
        if (string.IsNullOrEmpty(home))
        {
            throw new CommandLineException(
                $"error: {HomeVariable} is not set. The stand-in writes only under that folder and never into a real Claude home.");
        }

        if (!Path.IsPathFullyQualified(home))
        {
            throw new CommandLineException($"error: {HomeVariable} is '{home}', which is not a full path.");
        }

        return home;
    }

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NotAlphanumeric();
}
