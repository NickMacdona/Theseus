using Theseus.Core.Abstractions;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Launching;

/// <summary>
/// Finds <c>claude.exe</c>. A real executable is required, not a shell alias: the launcher shim
/// starts it with <c>CreateProcess</c>, which cannot run a batch file, a PowerShell script or a
/// shell function. The rules, first match wins: the path set in settings, which always wins and is
/// never second-guessed; a <c>claude.exe</c> on PATH; a package manager's <c>claude.cmd</c> shim on
/// PATH, followed to the executable it runs; the usual per-user install location.
/// </summary>
public sealed class ClaudeLocator : IClaudeLocator
{
    public const string ExecutableName = "claude.exe";

    public const string ShimName = "claude.cmd";

    /// <summary>Where a package manager's global install keeps the executable, relative to the folder of its shim.</summary>
    public static readonly IReadOnlyList<string> ShimTarget = ["node_modules", "@anthropic-ai", "claude-code", "bin", ExecutableName];

    private static readonly IReadOnlyList<string> NotProcessImages = [".cmd", ".bat", ".ps1", ".sh"];

    private readonly string _configuredPath;
    private readonly ClaudeLocatorEnvironment _environment;
    private readonly Lock _gate = new();
    private string? _lastLogged;

    /// <summary>Creates a locator, optionally pinned to a path the user chose in settings.</summary>
    public ClaudeLocator(string? configuredPath = null)
        : this(configuredPath, ClaudeLocatorEnvironment.Machine)
    {
    }

    public ClaudeLocator(string? configuredPath, ClaudeLocatorEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        _configuredPath = configuredPath ?? string.Empty;
        _environment = environment;
    }

    /// <summary>The usual per-user install location.</summary>
    public static string DefaultPath => DefaultPathUnder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public static string DefaultPathUnder(string userProfile) => Path.Combine(userProfile, ".local", "bin", ExecutableName);

    /// <inheritdoc />
    public string? Locate()
    {
        ClaudeLocation location = Find();

        string said = location.Path is { } found
            ? $"Claude Code is {found}, found by the rule: {Describe(location.Rule!.Value)}."
            : location.Failure!;

        lock (_gate)
        {
            if (said != _lastLogged)
            {
                _lastLogged = said;

                if (location.Path is null)
                {
                    TheseusLog.Warning("{Failure}", said);
                }
                else
                {
                    TheseusLog.Information("{Found}", said);
                }
            }
        }

        return location.Path;
    }

    /// <summary>Applies the rules in order and says which matched, or every place that was tried.</summary>
    public ClaudeLocation Find()
    {
        List<string> tried = [];

        if (!string.IsNullOrWhiteSpace(_configuredPath))
        {
            return Configured(_configuredPath.Trim());
        }

        IReadOnlyList<string> directories = PathDirectories();

        foreach (string directory in directories)
        {
            string candidate = Path.Combine(directory, ExecutableName);
            tried.Add(candidate);

            if (_environment.FileExists(candidate))
            {
                return ClaudeLocation.Found(candidate, ClaudeLocatorRule.OnPath, tried);
            }
        }

        foreach (string directory in directories)
        {
            string shim = Path.Combine(directory, ShimName);

            if (!_environment.FileExists(shim))
            {
                tried.Add($"{shim} (no shim)");
                continue;
            }

            string target = Path.Combine([directory, .. ShimTarget]);
            tried.Add(target);

            if (_environment.FileExists(target))
            {
                return ClaudeLocation.Found(target, ClaudeLocatorRule.BesideShim, tried);
            }
        }

        string fixedPath = DefaultPathUnder(_environment.UserProfile);
        tried.Add(fixedPath);

        if (_environment.FileExists(fixedPath))
        {
            return ClaudeLocation.Found(fixedPath, ClaudeLocatorRule.FixedLocation, tried);
        }

        return ClaudeLocation.Missing(
            $"Claude Code ({ExecutableName}) could not be found. Tried, in order: {string.Join("; ", tried)}. "
            + "Set its full path in settings.",
            tried);
    }

    public static string Describe(ClaudeLocatorRule rule) => rule switch
    {
        ClaudeLocatorRule.Configured => "the path set in settings",
        ClaudeLocatorRule.OnPath => $"{ExecutableName} on PATH",
        ClaudeLocatorRule.BesideShim => $"the executable a {ShimName} shim on PATH runs",
        ClaudeLocatorRule.FixedLocation => "the usual per-user install location",
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
    };

    private ClaudeLocation Configured(string configured)
    {
        string extension = Path.GetExtension(configured);

        if (NotProcessImages.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return ClaudeLocation.Missing(
                $"The Claude Code path in settings, {configured}, is a script, not an executable; the launcher can only start a real "
                + $"process image. Set it to the {ExecutableName} the script runs.",
                [configured]);
        }

        if (!Path.IsPathFullyQualified(configured))
        {
            return ClaudeLocation.Missing(
                $"The Claude Code path in settings, {configured}, is not a full path. Set it to the full path of {ExecutableName}.",
                [configured]);
        }

        return _environment.FileExists(configured)
            ? ClaudeLocation.Found(configured, ClaudeLocatorRule.Configured, [configured])
            : ClaudeLocation.Missing(
                $"The Claude Code path in settings, {configured}, does not exist. Nothing else is searched while a path is set.",
                [configured]);
    }

    private List<string> PathDirectories()
    {
        List<string> directories = [];

        foreach (string entry in _environment.PathVariable().Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string directory = entry.Trim().Trim('"');

            if (directory.Length == 0 || !Path.IsPathFullyQualified(directory))
            {
                TheseusLog.Debug("Skipped the PATH entry '{Entry}' while looking for Claude Code: it is not a full path", entry);
                continue;
            }

            directories.Add(directory);
        }

        return directories;
    }
}

public enum ClaudeLocatorRule
{
    Configured,
    OnPath,
    BesideShim,
    FixedLocation,
}

/// <summary>What the locator found, or why it found nothing.</summary>
/// <param name="Tried">Every place looked at, in order, up to and including the one that matched.</param>
public sealed record ClaudeLocation(string? Path, ClaudeLocatorRule? Rule, string? Failure, IReadOnlyList<string> Tried)
{
    public static ClaudeLocation Found(string path, ClaudeLocatorRule rule, IReadOnlyList<string> tried) =>
        new(path, rule, null, [.. tried]);

    public static ClaudeLocation Missing(string failure, IReadOnlyList<string> tried) =>
        new(null, null, failure, [.. tried]);
}

/// <summary>The parts of the machine the locator reads, so each rule can be tested without one.</summary>
/// <param name="PathVariable">Read on every search, so a PATH changed after startup is seen.</param>
public sealed record ClaudeLocatorEnvironment(Func<string> PathVariable, string UserProfile, Func<string, bool> FileExists)
{
    public static ClaudeLocatorEnvironment Machine { get; } = new(
        () => Environment.GetEnvironmentVariable("PATH") ?? string.Empty,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        File.Exists);
}
