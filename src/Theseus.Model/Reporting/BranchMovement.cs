using System.Globalization;
using Theseus.Model.Worktrees;

namespace Theseus.Model.Reporting;

/// <summary>
/// What happened to one card's branch in a standup's span (1.10, criteria 13 and 14): when it was cut, its own commits and
/// the branches merged in, oldest first. A branch that is its repo's trunk is everyone's, so for it only the commits that
/// touch the card's own folder count, and there is no cut or merge to say.
/// </summary>
/// <param name="Repo">The repo's folder.</param>
/// <param name="Branch">The branch.</param>
/// <param name="Cut">When the branch was cut in the span, or null.</param>
/// <param name="Commits">The card's own commits in the span.</param>
/// <param name="Merges">Merges and fast-forwards in the span.</param>
/// <param name="IsTrunk">Whether the branch is the repo's trunk, counted by folder.</param>
public sealed record BranchMovement(
    string Repo,
    string Branch,
    BranchReflogEntry? Cut,
    IReadOnlyList<BranchReflogEntry> Commits,
    IReadOnlyList<BranchReflogEntry> Merges,
    bool IsTrunk = false)
{
    /// <summary>Whether nothing happened to the branch in the span.</summary>
    public bool IsEmpty => Cut is null && Commits.Count == 0 && Merges.Count == 0;

    /// <summary>The branch's movement from its reflog, over the span from <paramref name="from"/> up to <paramref name="to"/>.</summary>
    public static BranchMovement Of(string repo, string branch, IReadOnlyList<BranchReflogEntry> reflog, DateTimeOffset from, DateTimeOffset to)
    {
        ArgumentNullException.ThrowIfNull(reflog);

        List<BranchReflogEntry> inSpan = reflog.Where(entry => entry.At >= from && entry.At < to).OrderBy(entry => entry.At).ToList();

        return new BranchMovement(repo, branch,
            inSpan.FirstOrDefault(entry => entry.Kind == BranchReflogKind.Created),
            [.. inSpan.Where(entry => entry.Kind == BranchReflogKind.Commit)],
            [.. inSpan.Where(entry => entry.Kind is BranchReflogKind.Merge or BranchReflogKind.FastForward)]);
    }

    /// <summary>The commits on a trunk branch that touch a card's folder, over the span.</summary>
    public static BranchMovement OnTrunk(IGit git, string repo, string branch, string folder, DateTimeOffset from, DateTimeOffset to)
    {
        ArgumentNullException.ThrowIfNull(git);

        GitResult result = git.Run(repo, "log", $"--since={from.ToString("O", CultureInfo.InvariantCulture)}",
            $"--until={to.ToString("O", CultureInfo.InvariantCulture)}", "--format=%H%x09%aI%x09%s", "--", folder);
        List<BranchReflogEntry> commits = [];

        if (result.Succeeded)
        {
            foreach (string line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] fields = line.Split('\t', 3);

                if (fields.Length == 3
                    && DateTimeOffset.TryParse(fields[1], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset at)
                    && at >= from && at < to)
                {
                    commits.Add(new BranchReflogEntry(at, BranchReflogKind.Commit, fields[2]));
                }
            }
        }

        return new BranchMovement(repo, branch, null, [.. commits.OrderBy(commit => commit.At)], [], IsTrunk: true);
    }
}
