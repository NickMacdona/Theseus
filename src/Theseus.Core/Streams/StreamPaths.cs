using Theseus.Core.Domain;

namespace Theseus.Core.Streams;

public static class StreamPaths
{
    public static string Worktree(string worktreesDirectory, string cardKey, string repo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worktreesDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(repo);

        return Path.GetFullPath(Path.Combine(worktreesDirectory, cardKey, repo));
    }

    public static string SuggestedBranch(string prefix, string cardKey) => (prefix ?? string.Empty) + cardKey;

    public static bool Same(string? left, string? right) =>
        !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right)
        && string.Equals(Normal(left), Normal(right), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    public static bool IsWithin(string path, string folder)
    {
        string inner = Normal(path);
        string outer = Normal(folder);

        return string.Equals(inner, outer, StringComparison.OrdinalIgnoreCase)
               || inner.StartsWith(outer + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether the card's working directory is not a place of its own: unset, used by another card,
    /// the clones folder or a folder above it, or one of the clones themselves. Only such a card,
    /// with no session yet, has its sessions moved into its first worktree.
    /// </summary>
    public static bool IsSharedWorkingDirectory(Workstream card, IEnumerable<Workstream> board, string clonesDirectory)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(board);

        if (string.IsNullOrWhiteSpace(card.WorkingDirectory) || !Path.IsPathFullyQualified(card.WorkingDirectory))
        {
            return true;
        }

        string own = card.WorkingDirectory;

        return board.Any(other => !string.Equals(other.Key, card.Key, StringComparison.OrdinalIgnoreCase) && Same(other.WorkingDirectory, own))
               || IsWithin(clonesDirectory, own)
               || Same(Path.GetDirectoryName(Normal(own)), clonesDirectory);
    }

    private static string Normal(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
