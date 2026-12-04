using Theseus.Model.Repos;

namespace Theseus.Model.Projects;

/// <summary>
/// What a card's row in a project says about its code, read from the repos the card's worktrees are in and the branch
/// they have checked out, never from the folder its sessions start in.
/// </summary>
/// <param name="Repos">Its Repos cell: each repo as its clone's place under the clones folder, or empty when none was found.</param>
/// <param name="Branch">The one branch its repos are on, when they agree on one that is not a trunk; null otherwise.</param>
public sealed record CardRowGuess(string Repos, string? Branch)
{
    /// <summary>Whether no repo was found, so the owner is asked and the row is read-only until he names one.</summary>
    public bool FoundNone => Repos.Length == 0;

    /// <summary>The guess for a card from the repos the board read for it.</summary>
    /// <param name="repos">The card's repos, as <see cref="CardRepos.Read"/> found them from its worktrees.</param>
    /// <param name="clonesFolder">The clones folder from the settings; empty names each repo by its folder alone.</param>
    public CardRowGuess(IReadOnlyList<CardRepo> repos, string? clonesFolder)
        : this(EntriesOf(repos, clonesFolder), OneBranchOf(repos))
    {
    }

    private static string EntriesOf(IReadOnlyList<CardRepo> repos, string? clonesFolder) =>
        string.Join(", ", repos.Select(repo => Entry(repo, clonesFolder)).Distinct(StringComparer.OrdinalIgnoreCase));

    private static string? OneBranchOf(IReadOnlyList<CardRepo> repos)
    {
        List<string> branches = [.. repos.Select(repo => repo.Branch).OfType<string>().Distinct(StringComparer.Ordinal)];

        return branches.Count == 1 && ProjectBranchRules.HasPrimary(branches[0]) ? branches[0] : null;
    }

    // A repo as a Repos cell names it: its clone's place under the clones folder, else its clone's folder name.
    private static string Entry(CardRepo repo, string? clonesFolder)
    {
        string clone = repo.ClonePath ?? repo.Path;

        if (!string.IsNullOrWhiteSpace(clonesFolder))
        {
            string relative = Path.GetRelativePath(Path.GetFullPath(clonesFolder), Path.GetFullPath(clone));

            if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative) && relative != ".")
            {
                return relative.Replace(Path.DirectorySeparatorChar, '/');
            }
        }

        return Path.GetFileName(clone.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    }
}
