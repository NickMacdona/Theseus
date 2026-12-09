using Theseus.Core.Launching;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Locks;

/// <summary>The locks feature's machine-level settings, in <c>features/locks.json</c>.</summary>
public sealed class LocksSettings
{
    public const string FeatureName = "locks";

    public const string DefaultShellToolMatcher = "Bash|PowerShell";

    /// <summary>The <c>PreToolUse</c> matcher naming the tools whose commands the guard checks.</summary>
    public string ShellToolMatcher { get; init; } = DefaultShellToolMatcher;
}

/// <summary>Registers the guard on the shell tools of every launch.</summary>
public sealed class LockGuardContributor : ILaunchContributor
{
    public const string PreToolUse = "PreToolUse";

    private readonly string _matcher;

    public LockGuardContributor(string matcher)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(matcher);

        _matcher = matcher;
    }

    public static string Command(string hookExecutablePath) => $"\"{hookExecutablePath}\" {HookProgram.GuardMode}";

    public void Contribute(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        draft.Hooks.Add(new LaunchHook(PreToolUse, _matcher, Command(draft.HookExecutablePath)));
    }
}
