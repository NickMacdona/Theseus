using System.Text.RegularExpressions;

namespace Theseus.Model.Worktrees;

/// <summary>The code repos a card's project row names, with what the project's Repos table says of each (AC 1 to 4).</summary>
public static partial class RowRepos
{
    private static readonly string[] Trunks = ["main", "master", "trunk", "develop", "HEAD"];

    /// <summary>
    /// Whether a row's branch is one Theseus makes worktrees on: a branch name that is not <c>none</c>, a placeholder or a
    /// trunk. A row on a trunk, or on none, is worked as it always was (AC 1).
    /// </summary>
    public static bool MakesWorktrees(string? branch)
    {
        string name = branch?.Trim() ?? string.Empty;

        return name.Length > 0
               && !string.Equals(name, "none", StringComparison.OrdinalIgnoreCase)
               && !Trunks.Contains(name, StringComparer.OrdinalIgnoreCase)
               && BranchName().IsMatch(name)
               && !name.Contains("..", StringComparison.Ordinal)
               && !name.Contains("//", StringComparison.Ordinal)
               && !name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The repos, in the row's order. The project's home is left out: a Repos row whose role is home, or an entry that is
    /// the project's own folder name and matches no Repos row, as a lead's row writes its home. A project may share its
    /// code repo's name, as Theseus does, and then the Repos row says it is code.
    /// </summary>
    public static IReadOnlyList<RowRepo> For(string? reposCell, string? projectText, string? projectName = null)
    {
        IReadOnlyList<RepoTableRow> table = RepoTable.Read(projectText);
        List<RowRepo> repos = new List<RowRepo>();

        foreach (string entry in RepoEntries.Split(reposCell))
        {
            RepoTableRow? row = table.FirstOrDefault(each => each.Match(entry) is not null);

            if (row is { IsHome: true }
                || (row is null && projectName is not null && string.Equals(entry, projectName, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string reference = row?.Match(entry) is { } matched && RepoEntries.Segments(matched).Count > RepoEntries.Segments(entry).Count
                ? matched
                : entry;

            repos.Add(new RowRepo(entry, reference, row?.IsWorkedInPlace ?? false));
        }

        return repos;
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._/-]*[A-Za-z0-9_]$")]
    private static partial Regex BranchName();
}
