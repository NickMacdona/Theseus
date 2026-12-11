using System.Globalization;
using System.Text.Json.Nodes;

namespace Theseus.Core.Events;

/// <summary>A watched pull request as a chip on its card. A record, so an unchanged one is not redrawn.</summary>
/// <param name="Status">active, merged or abandoned.</param>
/// <param name="Checks">pending, passed, failed or STALE; empty when the pull request has no build checks or is closed.</param>
/// <param name="TargetMoves">How often the target branch moved after the build checks last reported.</param>
/// <param name="Conflicts">The pull request has conflicts with its target branch.</param>
public sealed record PullRequestBadge(
    int Id,
    string Url,
    string Status,
    string Checks,
    int TargetMoves,
    bool Conflicts,
    string ToolTip)
{
    public bool TargetMoved => TargetMoves > 0;

    public string TargetMovedText => TargetMoves == 1 ? "target moved" : $"target moved {TargetMoves} times";
}

/// <summary>Stands for the watched pull requests a card has no room to show.</summary>
public sealed record PullRequestOverflowBadge(int Count)
{
    public string Text => $"+{Count}";

    public string ToolTip => $"{Count} more watched pull request{(Count == 1 ? string.Empty : "s")}; the card's drawer lists them all.";
}

/// <summary>A watched pull request as the card's drawer lists it, wholly in words.</summary>
/// <param name="Checks">One line per check: its name, kind, state, commit and when it last changed.</param>
public sealed record PullRequestDetail(string Heading, string Url, string Summary, string Checks);

public static class PullRequestView
{
    public const string StaleWord = "STALE";

    public static PullRequestBadge Badge(PullRequestRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        PullRequestState state = record.State;
        bool active = state.Status == PullRequestStatus.Active;

        return new PullRequestBadge(
            state.PullRequest.Id,
            state.PullRequest.Url,
            Word(state.Status),
            active ? Word(record.Verdict) : string.Empty,
            active ? record.TargetMovesSinceChecks : 0,
            record.HasConflicts,
            Heading(record));
    }

    public static PullRequestDetail Detail(PullRequestRecord record, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(zone);

        return new PullRequestDetail(
            Heading(record),
            record.State.PullRequest.Url,
            Summary(record, zone),
            string.Join('\n', record.State.Checks.Select(check => CheckLine(record, check, zone))));
    }

    /// <summary>A watched address no event source has reported yet.</summary>
    public static PullRequestDetail NotSeen(string url) =>
        new(url, url, "Not seen yet: no event source has reported this pull request.", string.Empty);

    /// <summary>What the ledger holds for a pull request, for a session that asks.</summary>
    public static JsonObject Facts(PullRequestRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        PullRequestState state = record.State;
        JsonArray checks = [];

        foreach (PullRequestCheck check in state.Checks)
        {
            checks.Add(new JsonObject
            {
                ["name"] = check.Name,
                ["kind"] = Word(check.Kind),
                ["state"] = Word(check.State),
                ["commit"] = check.Commit,
            });
        }

        return new JsonObject
        {
            ["id"] = state.PullRequest.Id,
            ["repo"] = state.Repo,
            ["title"] = state.PullRequest.Title,
            ["url"] = state.PullRequest.Url,
            ["status"] = Word(state.Status),
            ["sourceBranch"] = PullRequestUrl.BranchName(state.PullRequest.SourceBranch),
            ["targetBranch"] = PullRequestUrl.BranchName(state.PullRequest.TargetBranch),
            ["headCommit"] = state.HeadCommit,
            ["targetHeadCommit"] = state.TargetHeadCommit,
            ["mergeCommit"] = state.MergeCommit,
            ["buildChecks"] = record.Verdict == ChecksVerdict.None ? "none" : Word(record.Verdict).ToLowerInvariant(),
            ["targetMovedSinceBuildChecks"] = record.TargetMovedSinceChecks,
            ["targetMovesSinceBuildChecks"] = record.TargetMovesSinceChecks,
            ["mergeStatus"] = Word(record.MergeStatus),
            ["checks"] = checks,
            ["openThreads"] = state.OpenThreads,
            ["resolvedThreads"] = state.ResolvedThreads,
            ["reportedUtc"] = state.AtUtc.ToString("O", CultureInfo.InvariantCulture),
        };
    }

    public static string Word(PullRequestStatus status) => status switch
    {
        PullRequestStatus.Merged => "merged",
        PullRequestStatus.Abandoned => "abandoned",
        _ => "active",
    };

    public static string Word(ChecksVerdict verdict) => verdict switch
    {
        ChecksVerdict.Pending => "pending",
        ChecksVerdict.Passed => "passed",
        ChecksVerdict.Failed => "failed",
        ChecksVerdict.Stale => StaleWord,
        _ => string.Empty,
    };

    public static string Word(PullRequestMergeStatus status) => status switch
    {
        PullRequestMergeStatus.Clean => "clean",
        PullRequestMergeStatus.Conflicts => "conflicts",
        _ => "unknown",
    };

    public static string Word(PullRequestCheckKind kind) => kind == PullRequestCheckKind.Build ? "build" : "policy";

    public static string Word(PullRequestCheckState state) => state switch
    {
        PullRequestCheckState.Passed => "passed",
        PullRequestCheckState.Failed => "failed",
        PullRequestCheckState.Expired => "expired",
        _ => "pending",
    };

    private static string Heading(PullRequestRecord record)
    {
        PullRequestState state = record.State;

        return state.PullRequest.Title.Length == 0
            ? $"Pull request {state.PullRequest.Id} in {state.Repo}"
            : $"Pull request {state.PullRequest.Id} in {state.Repo}: {state.PullRequest.Title}";
    }

    private static string Summary(PullRequestRecord record, TimeZoneInfo zone)
    {
        PullRequestState state = record.State;
        string source = PullRequestUrl.BranchName(state.PullRequest.SourceBranch);
        string target = PullRequestUrl.BranchName(state.PullRequest.TargetBranch);
        List<string> lines =
        [
            $"{Capital(Word(state.Status))} since {At(record.StatusChangedUtc, zone)}, {source} into {target}.",
        ];

        if (state.Status == PullRequestStatus.Merged && state.MergeCommit is { Length: > 0 } merge)
        {
            lines.Add($"Merged as {Commits.Short(merge)}.");
        }

        if (state.Status != PullRequestStatus.Active)
        {
            return string.Join('\n', lines);
        }

        lines.Add($"Head {Commits.Short(state.HeadCommit)}{Since(record.HeadChangedUtc, zone)}; target {Commits.Short(state.TargetHeadCommit)}{Since(record.TargetChangedUtc, zone)}.");
        lines.Add(record.Verdict switch
        {
            ChecksVerdict.None => "No build checks.",
            ChecksVerdict.Stale => $"Build checks are stale: green is not for the current commit{Since(record.ChecksChangedUtc, zone)}.",
            _ => $"Build checks {Word(record.Verdict)}{Since(record.ChecksChangedUtc, zone)}.",
        });

        if (record.TargetMovedSinceChecks)
        {
            lines.Add(record.TargetMovesSinceChecks == 1
                ? "The target branch has moved since the build checks ran."
                : $"The target branch has moved {record.TargetMovesSinceChecks} times since the build checks ran.");
        }

        if (record.HasConflicts)
        {
            lines.Add($"Has conflicts with {target}.");
        }

        if (state.OpenThreads > 0 || state.ResolvedThreads > 0)
        {
            lines.Add($"Threads: {state.OpenThreads} open, {state.ResolvedThreads} resolved.");
        }

        return string.Join('\n', lines);
    }

    private static string CheckLine(PullRequestRecord record, PullRequestCheck check, TimeZoneInfo zone)
    {
        string against = check.Commit is { Length: > 0 } commit ? $" on {Commits.Short(commit)}" : string.Empty;
        string since = record.CheckChangedUtc.TryGetValue(check.Id, out DateTimeOffset changed)
            ? $", since {At(changed, zone)}"
            : string.Empty;

        return $"{check.Name} ({Word(check.Kind)}): {Word(check.State)}{against}{since}";
    }

    private static string Since(DateTimeOffset? changed, TimeZoneInfo zone) =>
        changed is { } at ? $" since {At(at, zone)}" : string.Empty;

    private static string At(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(time, zone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture);

    private static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];
}
