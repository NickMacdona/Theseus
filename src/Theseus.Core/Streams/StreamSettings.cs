namespace Theseus.Core.Streams;

/// <summary>The stream feature's settings, in <c>features/stream.json</c> under the data folder.</summary>
public sealed class StreamSettings
{
    public const string FeatureName = "stream";

    /// <summary>Where worktrees are made, as <c>&lt;this&gt;\&lt;card key&gt;\&lt;repo&gt;</c>.</summary>
    public string? WorktreesDirectory { get; init; }

    /// <summary>The folder holding the owner's clones, one subfolder per repository.</summary>
    public string? ClonesDirectory { get; init; }

    /// <summary>Put before the card key in a new card's suggested branch name.</summary>
    public string? BranchPrefix { get; init; }

    public IReadOnlyList<string> TrunkNames { get; init; } = ["main", "master", "trunk"];
}

/// <summary>What the settings and the machine allow the feature to do, decided once at startup.</summary>
public abstract record StreamSetup
{
    /// <summary>
    /// Cards behave as if the feature did not exist. <paramref name="TellOwner"/> is set when the
    /// owner asked for the feature and the machine cannot give it, so it is said on the board, not only in the log.
    /// </summary>
    public sealed record Inert(string Reason, bool TellOwner) : StreamSetup;

    /// <summary>Configured wrongly: shown to the owner, and no card with a stream may start.</summary>
    public sealed record Invalid(string Problem) : StreamSetup;

    public sealed record Ready(string WorktreesDirectory, string ClonesDirectory, string BranchPrefix,
        IReadOnlyList<string> TrunkNames, string GitExecutable) : StreamSetup;

    /// <param name="directoryExists">Whether a folder exists; injected so the decision is testable.</param>
    public static StreamSetup Decide(StreamSettings settings, string settingsPath, Func<string, bool> directoryExists, string? gitExecutable)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(directoryExists);

        if (string.IsNullOrWhiteSpace(settings.WorktreesDirectory) || string.IsNullOrWhiteSpace(settings.ClonesDirectory))
        {
            return new Inert(
                $"Worktrees are not made for cards: worktreesDirectory and clonesDirectory are not both set. To turn this on, set them in {settingsPath}", TellOwner: false);
        }

        List<string> problems = [];

        foreach ((string name, string value) in new[]
                 {
                     ("worktreesDirectory", settings.WorktreesDirectory),
                     ("clonesDirectory", settings.ClonesDirectory),
                 })
        {
            if (!Path.IsPathFullyQualified(value))
            {
                problems.Add($"{name} '{value}' is not a full path");
            }
            else if (!directoryExists(value))
            {
                problems.Add($"{name} '{value}' does not exist");
            }
        }

        if (settings.TrunkNames is not { Count: > 0 } trunks || trunks.Any(string.IsNullOrWhiteSpace))
        {
            problems.Add("trunkNames is empty or holds a blank name");
        }

        if (problems.Count > 0)
        {
            return new Invalid($"The stream settings in {settingsPath} are wrong: {string.Join("; ", problems)}.");
        }

        if (gitExecutable is null)
        {
            return new Inert("git was not found on the path, so worktrees are not made for cards. Install git or put it on the path, then restart.",
                TellOwner: true);
        }

        return new Ready(Path.GetFullPath(settings.WorktreesDirectory), Path.GetFullPath(settings.ClonesDirectory),
            settings.BranchPrefix ?? string.Empty, [.. settings.TrunkNames!], gitExecutable);
    }
}
