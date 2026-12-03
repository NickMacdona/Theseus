using System.Globalization;
using Theseus.Model.Worktrees;

namespace Theseus.Model.Reporting;

/// <summary>
/// Reads a branch's reflog (1.10): what happened to the branch itself, with times. <c>git log</c> over a span would count
/// every commit reachable from the branch, the trunk's included, and a branch cut today would show yesterday's trunk as its
/// work (research, 27 November). The reflog is local, which is where every card's worktree is.
/// </summary>
public static class BranchReflog
{
    private const string Format = "--format=%H%x09%gd%x09%gs";

    /// <summary>The branch's reflog, newest first; empty when the branch or its reflog does not exist.</summary>
    public static IReadOnlyList<BranchReflogEntry> Read(IGit git, string repo, string branch)
    {
        ArgumentNullException.ThrowIfNull(git);

        GitResult result = git.Run(repo, "reflog", "show", "--date=iso-strict", Format, $"refs/heads/{branch}", "--");

        return result.Succeeded ? Parse(result.Output) : [];
    }

    /// <summary>Reads the output of <c>git reflog show --date=iso-strict --format=%H%x09%gd%x09%gs</c>.</summary>
    public static IReadOnlyList<BranchReflogEntry> Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        List<BranchReflogEntry> entries = [];

        foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] fields = line.Split('\t', 3);
            int open = fields.Length == 3 ? fields[1].LastIndexOf("@{", StringComparison.Ordinal) : -1;

            if (open < 0 || !DateTimeOffset.TryParse(fields[1][(open + 2)..].TrimEnd('}'), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out DateTimeOffset at))
            {
                continue;
            }

            (BranchReflogKind kind, string? detail) = Read(fields[2]);
            entries.Add(new BranchReflogEntry(at, kind, detail));
        }

        return entries;
    }

    private static (BranchReflogKind Kind, string Detail) Read(string subject)
    {
        int colon = subject.IndexOf(": ", StringComparison.Ordinal);
        string action = colon < 0 ? subject : subject[..colon];
        string message = colon < 0 ? string.Empty : subject[(colon + 2)..];
        bool fastForward = message.StartsWith("Fast-forward", StringComparison.Ordinal);

        if (action == "branch" && message.StartsWith("Created from ", StringComparison.Ordinal))
        {
            return (BranchReflogKind.Created, Short(message["Created from ".Length..]));
        }

        if (action.StartsWith("merge ", StringComparison.Ordinal))
        {
            return (fastForward ? BranchReflogKind.FastForward : BranchReflogKind.Merge, Short(action["merge ".Length..]));
        }

        if (action == "pull" || action.StartsWith("pull ", StringComparison.Ordinal))
        {
            return (fastForward ? BranchReflogKind.FastForward : BranchReflogKind.Merge, string.Empty);
        }

        if (action == "commit (merge)")
        {
            return (BranchReflogKind.Merge, string.Empty);
        }

        if (action is "commit" or "commit (amend)" or "commit (initial)" or "cherry-pick" or "revert")
        {
            return (BranchReflogKind.Commit, message);
        }

        return (BranchReflogKind.Other, subject);
    }

    private static string Short(string reference) =>
        reference.StartsWith("refs/remotes/", StringComparison.Ordinal) ? reference["refs/remotes/".Length..]
        : reference.StartsWith("refs/heads/", StringComparison.Ordinal) ? reference["refs/heads/".Length..]
        : reference;
}
