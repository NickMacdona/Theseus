using Theseus.Core.Abstractions;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Launching;

/// <summary>
/// The single place a launch is finished: contributors add to the draft, then the board registers
/// its hook for the launch, names the card in the environment and indexes the session. To add
/// something to every launch, implement <see cref="ILaunchContributor"/>; do not edit this.
/// </summary>
public sealed class LaunchComposer
{
    public const string CardVariable = "THESEUS_CARD";

    public const string LaunchVariable = "THESEUS_LAUNCH";

    public const string HookExecutableName = "Theseus.Hook.exe";

    private static readonly IReadOnlyList<string> OwnVariables = [CardVariable, LaunchVariable, TheseusPaths.DataVariable];

    private readonly TheseusPaths _paths;
    private readonly ISystemClock _clock;
    private readonly PerLaunchSettings _settings;
    private readonly SessionIndex _index;

    public LaunchComposer(TheseusPaths paths, string hookExecutablePath, ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(hookExecutablePath);
        ArgumentNullException.ThrowIfNull(clock);

        _paths = paths;
        _clock = clock;
        HookExecutablePath = hookExecutablePath;
        _settings = new PerLaunchSettings(paths.LaunchSettingsDirectory, hookExecutablePath);
        _index = new SessionIndex(paths.SessionIndexDirectory);
    }

    public string HookExecutablePath { get; }

    /// <summary>
    /// The hook that ships beside the launcher. Sessions run a copy of the launcher's folder, which
    /// stays whole for as long as a session is running from it, so the hook a session's settings name
    /// outlives an upgrade of the installation.
    /// </summary>
    public static string HookBeside(string launcherPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(launcherPath);

        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(launcherPath))!, HookExecutableName);
    }

    /// <exception cref="InvalidOperationException">
    /// A contributor set a variable the board owns, the draft is both a resume and a fork, or one of
    /// its identifiers cannot name a file.
    /// </exception>
    public LaunchSpec Compose(LaunchDraft draft, IReadOnlyList<ILaunchContributor> contributors)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(contributors);

        draft.HookExecutablePath = HookExecutablePath;

        foreach (ILaunchContributor contributor in contributors)
        {
            contributor.Contribute(draft);

            if (OwnVariables.FirstOrDefault(draft.Environment.ContainsKey) is { } taken)
            {
                throw new InvalidOperationException(
                    $"{contributor.GetType().Name} set the environment variable {taken}, which the board sets itself for every launch.");
            }
        }

        if (draft.ForkFromSessionId is not null && draft.Spec.Mode == LaunchMode.Resume)
        {
            throw new InvalidOperationException(
                $"The launch of {draft.CardKey} is both a resume of {draft.SessionId} and a fork of {draft.ForkFromSessionId}. A fork runs under a new identifier.");
        }

        DateTimeOffset now = _clock.UtcNow;
        Dictionary<string, string> variables = new(draft.Environment, StringComparer.OrdinalIgnoreCase)
        {
            [CardVariable] = draft.CardKey,
            [LaunchVariable] = draft.LaunchId,
            [TheseusPaths.DataVariable] = _paths.DataDirectory,
        };

        _settings.Sweep(now);
        _index.Sweep(now);
        new SessionsSeen(_paths.SessionsSeenDirectory).Sweep(now);

        string settingsPath = _settings.Write(draft);

        _index.Write(new SessionIndexEntry(draft.SessionId, draft.CardKey, draft.LaunchId, HooksRegistered: true, now));

        return draft.Spec with
        {
            WorkingDirectory = draft.WorkingDirectory,
            AddDirectories = [.. draft.AddDirectories],
            Prompt = WithFacts(draft.Spec.Prompt, draft.OpeningFacts)!,
            PromptIfReminted = WithFacts(draft.Spec.PromptIfReminted, draft.OpeningFacts),
            SettingsPath = settingsPath,
            Environment = variables,
            ForkFromSessionId = draft.ForkFromSessionId,
            Wrapper = draft.Wrapper,
        };
    }

    private static string? WithFacts(string? opening, IList<string> facts)
    {
        if (opening is null || facts.Count == 0)
        {
            return opening;
        }

        string lines = string.Join(System.Environment.NewLine, facts);

        return string.IsNullOrWhiteSpace(opening)
            ? lines
            : $"{opening}{System.Environment.NewLine}{System.Environment.NewLine}{lines}";
    }
}
