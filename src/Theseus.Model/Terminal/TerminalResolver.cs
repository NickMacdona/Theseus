using System.Diagnostics;
using Theseus.Model.Diagnostics;

namespace Theseus.Model.Terminal;

/// <inheritdoc />
public sealed class TerminalResolver : ITerminalResolver
{
    private const string ProcessName = "WindowsTerminal";

    private readonly string _configuredPath;
    private readonly RefusedTerminals _refused;

    /// <summary>Creates a resolver, optionally pinned to a path the user chose in settings.</summary>
    /// <param name="configuredPath">The terminal set in Options, or empty to find one.</param>
    /// <param name="refused">Executables Windows has refused this run. Defaults to the shared record.</param>
    public TerminalResolver(string? configuredPath = null, RefusedTerminals? refused = null)
    {
        _configuredPath = configuredPath ?? string.Empty;
        _refused = refused ?? RefusedTerminals.Shared;
    }

    /// <summary>The <c>wt.exe</c> app execution alias for the current user, whether or not it exists.</summary>
    public static string AliasPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "WindowsApps", "wt.exe");

    /// <inheritdoc />
    public TerminalResolution Resolve()
    {
        if (!string.IsNullOrWhiteSpace(_configuredPath) && File.Exists(_configuredPath))
        {
            return new TerminalResolution(_configuredPath, TerminalSource.RunningInstance, 0);
        }

        string? alias = File.Exists(AliasPath) ? AliasPath : null;

        return TerminalSelector.Choose(RunningTerminalPaths(), alias, InstalledTerminals.Paths(), _refused);
    }

    private static List<string> RunningTerminalPaths()
    {
        List<string> paths = new List<string>();

        foreach (Process process in Process.GetProcessesByName(ProcessName))
        {
            using (process)
            {
                if (ProcessImagePath.For(process.Id) is { } fileName)
                {
                    paths.Add(fileName);
                }
                else
                {
                    TheseusLog.Debug("Could not read the image path of terminal process {Pid}", process.Id);
                }
            }
        }

        return paths;
    }
}
