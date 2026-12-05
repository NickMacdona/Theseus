namespace Theseus.Model.Repos;

/// <summary>
/// The repositories a card covers, found from its extra directories. A workstream
/// may span repos on one branch name with a worktree per repo, so a card is not one repository; the owner's
/// convention already lists a card's worktrees among its extra directories, and a session can only work where it has
/// been given access, so that list is where a card's repos are declared.
/// </summary>
public static class CardRepos
{
    /// <summary>
    /// Each repository the directories lead to, once, in the order first reached: the repository a directory is in,
    /// or, for a directory not inside one, each repository directly beneath it (a feature folder).
    /// </summary>
    public static IReadOnlyList<string> Find(IEnumerable<string> addDirectories)
    {
        ArgumentNullException.ThrowIfNull(addDirectories);

        List<string> found = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? directory in addDirectories.Where(directory => !string.IsNullOrWhiteSpace(directory) && !IsNetwork(directory)))
        {
            foreach (string root in RootsFrom(directory))
            {
                if (seen.Add(RealLocation(root)))
                {
                    found.Add(root);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// A folder on another machine is skipped without being touched: the board reads repos on every refresh, and an
    /// unreachable server stalled one for 2.5 s in verification (card-branches pass 2, F2).
    /// </summary>
    private static bool IsNetwork(string directory) =>
        directory.StartsWith(@"\\", StringComparison.Ordinal) || directory.StartsWith("//", StringComparison.Ordinal);

    /// <summary>Where a repository really is, so a link or junction to it does not count it twice (F3).</summary>
    private static string RealLocation(string root)
    {
        string trimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        try
        {
            return new DirectoryInfo(trimmed).ResolveLinkTarget(returnFinalTarget: true)?.FullName
                       .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                   ?? trimmed;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return trimmed;
        }
    }

    /// <summary>The repositories the directories lead to, each with the branch it has checked out.</summary>
    public static IReadOnlyList<CardRepo> Read(IEnumerable<string> addDirectories) =>
        [.. Find(addDirectories).Select(root => new CardRepo(root, new DirectoryInfo(root).Name, GitBranchReader.Read(root))
        {
            ClonePath = CloneOf(root),
        })];

    private static IEnumerable<string> RootsFrom(string directory)
    {
        if (GitRepository.RootOf(directory) is { } root)
        {
            return [root];
        }

        try
        {
            return Directory.Exists(directory)
                ? [.. Directory.EnumerateDirectories(directory).Where(GitRepository.IsRoot).Select(Path.GetFullPath)
                    .Order(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    // The root itself for a clone; for a worktree, the clone whose .git folder holds it; null when its pointer cannot be followed.
    private static string? CloneOf(string root)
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
