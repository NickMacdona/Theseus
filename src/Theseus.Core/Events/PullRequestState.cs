using System.Text.Json.Serialization;

namespace Theseus.Core.Events;

public enum PullRequestStatus
{
    Active,
    Merged,
    Abandoned,
}

public enum PullRequestCheckKind
{
    Build,
    Policy,
}

public enum PullRequestCheckState
{
    Pending,
    Passed,
    Failed,
    Expired,
}

/// <summary>Whether the pull request merges into its target without conflicts, as its host last worked out.</summary>
public enum PullRequestMergeStatus
{
    /// <summary>Not reported, or the host has not worked it out yet: it reports this while it recomputes.</summary>
    Unknown,
    Clean,
    Conflicts,
}

public enum PullRequestThreadStatus
{
    Open,
    Resolved,
}

public sealed record PullRequestRef(int Id, string Url, string Title, string SourceBranch, string TargetBranch);

/// <param name="Id">Stable within the pull request. Two checks can share a <paramref name="Name"/>.</param>
/// <param name="Commit">The commit the check ran against. Only build checks carry one.</param>
public sealed record PullRequestCheck(
    string Id,
    string Name,
    PullRequestCheckKind Kind,
    PullRequestCheckState State,
    string? Commit);

/// <summary>
/// One <c>pr.state</c> line: a pull request as its host shows it now. An event source repeats it
/// on every poll and keeps no history, so the same state arrives many times.
/// </summary>
/// <param name="Checks">Ordered by <see cref="PullRequestCheck.Id"/>.</param>
/// <param name="MergeStatus">The line's optional <c>mergeStatus</c>: <c>clean</c>, <c>conflicts</c> or <c>unknown</c>, absent meaning unknown.</param>
public sealed record PullRequestState(
    DateTimeOffset AtUtc,
    string Repo,
    PullRequestRef PullRequest,
    PullRequestStatus Status,
    string HeadCommit,
    string TargetHeadCommit,
    string? MergeCommit,
    IReadOnlyList<PullRequestCheck> Checks,
    int OpenThreads,
    int ResolvedThreads,
    PullRequestMergeStatus MergeStatus = PullRequestMergeStatus.Unknown)
{
    [JsonIgnore]
    public IEnumerable<PullRequestCheck> BuildChecks => Checks.Where(check => check.Kind == PullRequestCheckKind.Build);

    /// <summary>
    /// Whether two lines say the same thing about the pull request. The time of the line and the
    /// form of its address differ from poll to poll without anything having happened.
    /// </summary>
    public bool SaysTheSameAs(PullRequestState other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return string.Equals(Repo, other.Repo, StringComparison.OrdinalIgnoreCase)
               && PullRequest.Id == other.PullRequest.Id
               && PullRequest.Title == other.PullRequest.Title
               && PullRequest.SourceBranch == other.PullRequest.SourceBranch
               && PullRequest.TargetBranch == other.PullRequest.TargetBranch
               && Status == other.Status
               && Commits.Same(HeadCommit, other.HeadCommit)
               && Commits.Same(TargetHeadCommit, other.TargetHeadCommit)
               && Commits.Same(MergeCommit, other.MergeCommit)
               && OpenThreads == other.OpenThreads
               && ResolvedThreads == other.ResolvedThreads
               && MergeStatus == other.MergeStatus
               && Checks.SequenceEqual(other.Checks);
    }
}

public sealed record PullRequestComment(int Id, string Author, bool IsOwner, DateTimeOffset AtUtc, string Text);

/// <summary>One <c>pr.thread</c> line, passed on to subscribers exactly as often as the source sends it.</summary>
public sealed record PullRequestThread(
    PullRequestRef PullRequest,
    int ThreadId,
    PullRequestThreadStatus Status,
    string? File,
    int? Line,
    string? Commit,
    IReadOnlyList<PullRequestComment> Comments);

public static class Commits
{
    public const int ShortLength = 7;

    public static bool Same(string? left, string? right) =>
        string.Equals(left ?? string.Empty, right ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    public static string Short(string? commit) =>
        string.IsNullOrEmpty(commit) ? "an unknown commit" : commit.Length <= ShortLength ? commit : commit[..ShortLength];
}
