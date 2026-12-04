namespace Theseus.Model.Repos;

/// <summary>
/// Where a git repository starts, from the file system alone and without running git: the directory holding its
/// <c>.git</c>, which is a folder in a clone and a file in a worktree.
/// </summary>
public static class GitRepository
{
    /// <summary>The repository root at or above <paramref name="path"/>, or null when it is not inside one.</summary>
    public static string? RootOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            for (DirectoryInfo? current = new DirectoryInfo(Path.GetFullPath(path)); current is not null; current = current.Parent)
            {
                if (!current.Exists)
                {
                    return null;
                }

                if (IsRoot(current.FullName))
                {
                    return current.FullName;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or NotSupportedException)
        {
            return null;
        }

        return null;
    }

    /// <summary>Whether this directory itself holds a <c>.git</c> folder or file.</summary>
    public static bool IsRoot(string directory)
    {
        string marker = Path.Combine(directory, ".git");

        return Directory.Exists(marker) || File.Exists(marker);
    }

    /// <summary>
    /// The clone a repository root belongs to: the root itself for a clone, and for a worktree the clone whose
    /// <c>.git</c> folder holds it; null when the worktree's pointer cannot be followed.
    /// </summary>
    public static string? CloneOf(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);

        string marker = Path.Combine(root, ".git");

        try
        {
            if (Directory.Exists(marker))
            {
                return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }

            if (!File.Exists(marker) || PointedAt(root, File.ReadAllText(marker)) is not { } gitDirectory)
            {
                return null;
            }

            string commonFile = Path.Combine(gitDirectory, "commondir");
            string common = File.Exists(commonFile)
                ? Path.GetFullPath(Path.Combine(gitDirectory, File.ReadAllText(commonFile).Trim()))
                : gitDirectory;
            DirectoryInfo commonFolder = new DirectoryInfo(common.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

            return string.Equals(commonFolder.Name, ".git", StringComparison.OrdinalIgnoreCase) ? commonFolder.Parent?.FullName : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or NotSupportedException)
        {
            return null;
        }
    }

    private static string? PointedAt(string root, string pointer)
    {
        string text = pointer.Trim();

        if (!text.StartsWith("gitdir:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string target = text["gitdir:".Length..].Trim();

        return Path.GetFullPath(Path.IsPathRooted(target) ? target : Path.Combine(root, target));
    }
}
