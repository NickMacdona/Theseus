using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Events;

namespace Theseus.Tests.Events;

/// <summary>Synthetic pull request states, and the lines an event source would send for them.</summary>
internal static class Pr
{
    public const string Repo = "sample-repo";

    public const string Url = "https://example.test/sample-org/sample-repo/pullrequest/123";

    /// <summary>The same pull request as its host addresses it when it is found through a branch.</summary>
    public const string CanonicalUrl = "https://example.test/Sample-Org/_git/Sample-Repo/pullrequest/123";

    public const string Title = "Add the thing";

    public const string Head = "2222222bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    public const string OldHead = "1111111aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    public const string Target = "4c4c4c4ddddddddddddddddddddddddddddddddd";

    public const string MovedTarget = "5d6e7f8eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";

    public const string Merge = "1a2b3c4fffffffffffffffffffffffffffffffff";

    public static readonly DateTimeOffset T0 = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    public static PullRequestState State(
        PullRequestStatus status = PullRequestStatus.Active,
        string head = Head,
        string target = Target,
        string? merge = null,
        int minute = 0,
        string url = Url,
        int id = 123,
        string repo = Repo,
        int open = 0,
        string sourceBranch = "refs/heads/feature/sample",
        PullRequestMergeStatus mergeStatus = PullRequestMergeStatus.Unknown,
        params PullRequestCheck[] checks) =>
        new(
            T0.AddMinutes(minute),
            repo,
            new PullRequestRef(id, url, Title, sourceBranch, "refs/heads/main"),
            status,
            head,
            target,
            merge,
            [.. checks.OrderBy(check => check.Id, StringComparer.Ordinal)],
            open,
            0,
            mergeStatus);

    public static PullRequestCheck Build(string id, PullRequestCheckState state, string? commit = Head, string? name = null) =>
        new(id, name ?? "build " + id, PullRequestCheckKind.Build, state, commit);

    public static PullRequestCheck Policy(string id, PullRequestCheckState state) =>
        new(id, "policy " + id, PullRequestCheckKind.Policy, state, null);

    /// <summary>The <c>pr.state</c> line for a state, as the contract with an event source spells it.</summary>
    public static string Line(PullRequestState state)
    {
        JsonArray checks = [];

        foreach (PullRequestCheck check in state.Checks)
        {
            checks.Add(new JsonObject
            {
                ["id"] = check.Id,
                ["name"] = check.Name,
                ["kind"] = PullRequestView.Word(check.Kind),
                ["state"] = PullRequestView.Word(check.State),
                ["commit"] = check.Commit,
            });
        }

        return new JsonObject
        {
            ["v"] = 1,
            ["type"] = "pr.state",
            ["at"] = state.AtUtc.ToString("O"),
            ["repo"] = state.Repo,
            ["pullRequest"] = new JsonObject
            {
                ["id"] = state.PullRequest.Id,
                ["url"] = state.PullRequest.Url,
                ["title"] = state.PullRequest.Title,
                ["sourceBranch"] = state.PullRequest.SourceBranch,
                ["targetBranch"] = state.PullRequest.TargetBranch,
            },
            ["status"] = PullRequestView.Word(state.Status),
            ["headCommit"] = state.HeadCommit,
            ["targetHeadCommit"] = state.TargetHeadCommit,
            ["mergeCommit"] = state.MergeCommit,
            ["checks"] = checks,
            ["threads"] = new JsonObject { ["open"] = state.OpenThreads, ["resolved"] = state.ResolvedThreads },
            ["mergeStatus"] = PullRequestView.Word(state.MergeStatus),
        }.ToJsonString();
    }

    public static string Status(string state, string message) =>
        new JsonObject { ["v"] = 1, ["type"] = "source.status", ["state"] = state, ["message"] = message }.ToJsonString();

    public static string TempFolder(string name)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"theseus-{name}-{Guid.NewGuid():N}");

        Directory.CreateDirectory(folder);

        return folder;
    }

    public sealed class Clock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = T0;
    }
}
