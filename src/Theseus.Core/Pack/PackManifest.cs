namespace Theseus.Core.Pack;

/// <summary>
/// A validated <c>pack.json</c>. Every command and every path-like argument is already resolved:
/// a path is absolute and inside <see cref="Root"/>, a bare name is left for PATH to resolve at use.
/// Stage facts are kept exactly as written, relative to <see cref="Root"/>.
/// </summary>
public sealed record PackManifest(
    string Root,
    string Name,
    PackLauncher? Launcher,
    IReadOnlyList<PackEventSource> EventSources,
    IReadOnlyList<PackAction> Actions,
    IReadOnlyList<PackGuard> Guards,
    IReadOnlyList<PackStage> Stages,
    IReadOnlyList<PackLock> Locks);

public sealed record PackLauncher(string PackRoot, string Command, IReadOnlyList<string> Arguments);

public sealed record PackEventSource(string Name, string PackRoot, string Command, IReadOnlyList<string> Arguments);

public sealed record PackAction(string Name, string PackRoot, string Command, IReadOnlyList<string> Arguments, TimeSpan Timeout)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);
}

public sealed record PackGuard(
    string Name,
    string PackRoot,
    string Event,
    string? Matcher,
    string Command,
    IReadOnlyList<string> Arguments)
{
    public static readonly IReadOnlyList<string> SupportedEvents =
        ["PreToolUse", "PostToolUse", "UserPromptSubmit", "Stop", "SessionStart"];
}

public sealed record PackStage(string Name, IReadOnlyList<string> HoldsLocks, IReadOnlyDictionary<string, string> Facts);

public sealed record PackLock(string Name, IReadOnlyList<string> CommandPatterns);

/// <summary>One problem in a pack, located by the JSON path of the offending value.</summary>
public sealed record PackError(string JsonPath, string Message);
