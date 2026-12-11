using System.Text.Json.Serialization;

namespace Theseus.Core.Events;

/// <summary>What the ledger keeps for one pull request: its last state and what was concluded from it.</summary>
/// <param name="Urls">Every address the pull request has been reported under: the one it was watched by and the host's own.</param>
/// <param name="Verdict">The verdict on its build checks that was last announced or shown.</param>
/// <param name="StaleSightings">How many polls in a row have shown a pass against another commit without it being believed yet.</param>
/// <param name="TargetMovesSinceChecks">How often the target branch moved after the build checks last reported.</param>
/// <param name="CheckChangedUtc">When each check last changed state or commit, by check id.</param>
/// <param name="MergeStatus">The last merge status the host settled on: an unknown reading leaves it as it was.</param>
/// <param name="Occurrence">
/// How many of its states derived facts. Each derivation is a transition, so a fact that comes out
/// again under a new number became true again after something else was true; one that comes out
/// under the same number is the same derivation repeated after <see cref="PullRequestLedger.Restore"/>
/// or a restart that lost the write.
/// </param>
public sealed record PullRequestRecord(
    PullRequestState State,
    IReadOnlyList<string> Urls,
    ChecksVerdict Verdict,
    int StaleSightings,
    int TargetMovesSinceChecks,
    DateTimeOffset FirstSeenUtc,
    DateTimeOffset StatusChangedUtc,
    DateTimeOffset? HeadChangedUtc,
    DateTimeOffset? TargetChangedUtc,
    DateTimeOffset? ChecksChangedUtc,
    IReadOnlyDictionary<string, DateTimeOffset> CheckChangedUtc,
    PullRequestMergeStatus MergeStatus,
    int Occurrence)
{
    [JsonIgnore]
    public bool TargetMovedSinceChecks => TargetMovesSinceChecks > 0;

    [JsonIgnore]
    public bool HasConflicts => State.Status == PullRequestStatus.Active && MergeStatus == PullRequestMergeStatus.Conflicts;

    [JsonIgnore]
    public string Key => KeyFor(State.Repo, State.PullRequest.Id);

    [JsonIgnore]
    public DateTimeOffset LastChangedUtc => new[]
    {
        StatusChangedUtc,
        HeadChangedUtc ?? FirstSeenUtc,
        TargetChangedUtc ?? FirstSeenUtc,
        ChecksChangedUtc ?? FirstSeenUtc,
    }.Max();

    public bool IsAt(string url) => Urls.Any(known => PullRequestUrl.Same(known, url));

    public static string KeyFor(string repo, int id) => $"{repo.ToLowerInvariant()}#{id}";
}

public static class PullRequestUrl
{
    public static string Normalise(string url) => url.Trim().TrimEnd('/');

    public static bool Same(string left, string right) =>
        string.Equals(Normalise(left), Normalise(right), StringComparison.OrdinalIgnoreCase);

    /// <summary>A branch as a plain name, whichever way the host or git wrote it.</summary>
    public static string BranchName(string? branch)
    {
        const string heads = "refs/heads/";

        string name = (branch ?? string.Empty).Trim();

        return name.StartsWith(heads, StringComparison.OrdinalIgnoreCase) ? name[heads.Length..] : name;
    }
}
