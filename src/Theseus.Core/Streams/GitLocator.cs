namespace Theseus.Core.Streams;

/// <summary>Finds git on the path without starting it.</summary>
public static class GitLocator
{
    /// <returns>The full path of the git executable, or null when no folder on the path has one.</returns>
    public static string? Find(string? pathVariable)
    {
        if (string.IsNullOrWhiteSpace(pathVariable))
        {
            return null;
        }

        string name = OperatingSystem.IsWindows() ? "git.exe" : "git";

        foreach (string folder in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string trimmed = folder.Trim('"');

            if (trimmed.Length == 0 || !Path.IsPathFullyQualified(trimmed))
            {
                continue;
            }

            string candidate = Path.Combine(trimmed, name);

            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
