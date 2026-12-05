using Microsoft.Win32;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>Where Microsoft Edge is installed, as Windows records it under App Paths.</summary>
public sealed class EdgeExecutable
{
    private const string AppPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe";

    /// <summary>The full path of msedge.exe, or null when Windows records none that exists.</summary>
    public string? Find()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        foreach (RegistryKey hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            using RegistryKey? key = hive.OpenSubKey(AppPaths);

            if (key?.GetValue(null) is string path && File.Exists(path.Trim('"')))
            {
                return path.Trim('"');
            }
        }

        return null;
    }
}
