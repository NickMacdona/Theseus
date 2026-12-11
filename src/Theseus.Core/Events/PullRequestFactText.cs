using Theseus.Core.Mailbox;

namespace Theseus.Core.Events;

/// <summary>
/// The words a session is given for a fact. Each sentence states what is now true and names the
/// pull request, repo, branch and commits involved; none says what to do about it.
/// </summary>
public static class PullRequestFactText
{
    public const int MaxTitleLength = 120;

    private const int MaxNamesLength = 300;

    public static string For(PullRequestFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);

        PullRequestState state = fact.State;
        string target = PullRequestUrl.BranchName(state.PullRequest.TargetBranch);
        string head = Commits.Short(state.HeadCommit);

        string text = fact.Kind switch
        {
            PullRequestFactKind.Merged => state.MergeCommit is { Length: > 0 } merge
                ? $"{Named(state)} merged into {target} as {Commits.Short(merge)}."
                : $"{Named(state)} merged into {target}.",

            PullRequestFactKind.Abandoned => $"{Named(state)} was abandoned.",

            PullRequestFactKind.TargetMoved =>
                $"The target branch {target} of {Lower(Named(state))} moved to {Commits.Short(state.TargetHeadCommit)}"
                + (ChecksReading.HasResults(state)
                    ? "; the pull request's last validation ran against an older target."
                    : "."),

            PullRequestFactKind.ChecksPassed => $"Checks on {Lower(Named(state))} passed on its current commit {head}.",

            PullRequestFactKind.ChecksFailed =>
                $"Checks on {Lower(Named(state))} failed on its current commit {head}: {Names(state, PullRequestCheckState.Failed)}.",

            PullRequestFactKind.ChecksStale => Stale(state, head),

            PullRequestFactKind.HasConflicts =>
                $"{Named(state)} has conflicts with its target branch {target}; its current commit is {head}.",

            PullRequestFactKind.ConflictsCleared =>
                $"{Named(state)} no longer has conflicts with its target branch {target}; its current commit is {head}.",

            _ => throw new ArgumentOutOfRangeException(nameof(fact), fact.Kind, "A fact of this kind has no text."),
        };

        return text.Length <= SessionMessage.MaxTextLength ? text : text[..SessionMessage.MaxTextLength];
    }

    private static string Stale(PullRequestState state, string head)
    {
        if (state.BuildChecks.Any(check => check.State == PullRequestCheckState.Expired))
        {
            return $"Checks on {Lower(Named(state))} have expired: {Names(state, PullRequestCheckState.Expired)}. Its current commit is {head}.";
        }

        string? ranAgainst = state.BuildChecks
            .Where(check => check.State == PullRequestCheckState.Passed && !ChecksReading.IsCurrent(check, state))
            .Select(check => check.Commit)
            .FirstOrDefault();

        return $"Checks on {Lower(Named(state))} show passed but ran against {Commits.Short(ranAgainst)}, not its current commit {head}.";
    }

    private static string Named(PullRequestState state)
    {
        string title = state.PullRequest.Title.ReplaceLineEndings(" ").Trim();

        if (title.Length > MaxTitleLength)
        {
            title = title[..MaxTitleLength] + "...";
        }

        return title.Length == 0
            ? $"Pull request {state.PullRequest.Id} in repo {state.Repo}"
            : $"Pull request {state.PullRequest.Id} \"{title}\" in repo {state.Repo}";
    }

    private static string Lower(string named) => char.ToLowerInvariant(named[0]) + named[1..];

    private static string Names(PullRequestState state, PullRequestCheckState wanted)
    {
        string names = string.Join(", ", state.BuildChecks
            .Where(check => check.State == wanted)
            .Select(check => check.Name)
            .Distinct(StringComparer.Ordinal));

        return names.Length <= MaxNamesLength ? names : names[..MaxNamesLength] + "...";
    }
}
