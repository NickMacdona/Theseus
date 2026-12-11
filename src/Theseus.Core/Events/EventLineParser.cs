using System.Globalization;
using System.Text.Json;

namespace Theseus.Core.Events;

/// <summary>
/// Reads one JSON line from an event source. Never throws for a bad line: whatever cannot be read
/// comes back as <see cref="EventLine.Skipped"/> with the reason.
/// </summary>
public static class EventLineParser
{
    public const int SupportedVersion = 1;

    public const string StateType = "pr.state";

    public const string ThreadType = "pr.thread";

    public const string StatusType = "source.status";

    /// <param name="receivedUtc">Stands in for a line's own time when it does not carry one.</param>
    public static EventLine Parse(string line, DateTimeOffset receivedUtc)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return new EventLine.Skipped("an empty line");
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException exception)
        {
            return new EventLine.Skipped($"not valid JSON: {exception.Message}");
        }

        using (document)
        {
            try
            {
                return Read(document.RootElement, receivedUtc);
            }
            catch (LineFormatException exception)
            {
                return new EventLine.Skipped(exception.Message);
            }
        }
    }

    private static EventLine Read(JsonElement root, DateTimeOffset receivedUtc)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new LineFormatException("the line is not a JSON object");
        }

        if (!root.TryGetProperty("v", out JsonElement version)
            || version.ValueKind != JsonValueKind.Number
            || !version.TryGetInt32(out int number)
            || number != SupportedVersion)
        {
            throw new LineFormatException(
                $"version {(root.TryGetProperty("v", out JsonElement given) ? given.GetRawText() : "missing")} is not supported; this build reads version {SupportedVersion}");
        }

        string type = RequiredText(root, "type");

        return type switch
        {
            StateType => new EventLine.State(ReadState(root, receivedUtc)),
            ThreadType => new EventLine.Thread(ReadThread(root, receivedUtc)),
            StatusType => new EventLine.Status(
                Choice(root, "state", ("ok", EventSourceHealth.Ok), ("degraded", EventSourceHealth.Degraded)),
                OptionalText(root, "message") ?? string.Empty),
            _ => throw new LineFormatException($"the type '{type}' is not known"),
        };
    }

    private static PullRequestState ReadState(JsonElement root, DateTimeOffset receivedUtc)
    {
        List<PullRequestCheck> checks = [];

        if (root.TryGetProperty("checks", out JsonElement checksElement) && checksElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement check in checksElement.EnumerateArray())
            {
                string id = RequiredText(check, "id");

                checks.Add(new PullRequestCheck(
                    id,
                    OptionalText(check, "name") ?? id,
                    Choice(check, "kind", ("build", PullRequestCheckKind.Build), ("policy", PullRequestCheckKind.Policy)),
                    Choice(check, "state",
                        ("pending", PullRequestCheckState.Pending),
                        ("passed", PullRequestCheckState.Passed),
                        ("failed", PullRequestCheckState.Failed),
                        ("expired", PullRequestCheckState.Expired)),
                    OptionalText(check, "commit")));
            }
        }

        // A source is free to list checks in any order; a fixed one keeps two polls of the same state equal.
        checks.Sort((left, right) => string.CompareOrdinal(left.Id, right.Id));

        int open = 0;
        int resolved = 0;

        if (root.TryGetProperty("threads", out JsonElement threads) && threads.ValueKind == JsonValueKind.Object)
        {
            open = OptionalNumber(threads, "open") ?? 0;
            resolved = OptionalNumber(threads, "resolved") ?? 0;
        }

        return new PullRequestState(
            OptionalTime(root, "at") ?? receivedUtc,
            RequiredText(root, "repo"),
            ReadPullRequest(root),
            Choice(root, "status",
                ("active", PullRequestStatus.Active),
                ("merged", PullRequestStatus.Merged),
                ("abandoned", PullRequestStatus.Abandoned)),
            OptionalText(root, "headCommit") ?? string.Empty,
            OptionalText(root, "targetHeadCommit") ?? string.Empty,
            OptionalText(root, "mergeCommit"),
            checks,
            open,
            resolved,
            root.TryGetProperty("mergeStatus", out JsonElement mergeStatus) && mergeStatus.ValueKind != JsonValueKind.Null
                ? Choice(root, "mergeStatus",
                    ("clean", PullRequestMergeStatus.Clean),
                    ("conflicts", PullRequestMergeStatus.Conflicts),
                    ("unknown", PullRequestMergeStatus.Unknown))
                : PullRequestMergeStatus.Unknown);
    }

    private static PullRequestThread ReadThread(JsonElement root, DateTimeOffset receivedUtc)
    {
        List<PullRequestComment> comments = [];

        if (root.TryGetProperty("comments", out JsonElement commentsElement) && commentsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement comment in commentsElement.EnumerateArray())
            {
                comments.Add(new PullRequestComment(
                    RequiredNumber(comment, "id"),
                    OptionalText(comment, "author") ?? string.Empty,
                    comment.TryGetProperty("isOwner", out JsonElement owner) && owner.ValueKind == JsonValueKind.True,
                    OptionalTime(comment, "at") ?? receivedUtc,
                    OptionalText(comment, "text") ?? string.Empty));
            }
        }

        return new PullRequestThread(
            ReadPullRequest(root),
            RequiredNumber(root, "threadId"),
            Choice(root, "status", ("open", PullRequestThreadStatus.Open), ("resolved", PullRequestThreadStatus.Resolved)),
            OptionalText(root, "file"),
            OptionalNumber(root, "line"),
            OptionalText(root, "commit"),
            comments);
    }

    private static PullRequestRef ReadPullRequest(JsonElement root)
    {
        if (!root.TryGetProperty("pullRequest", out JsonElement pullRequest) || pullRequest.ValueKind != JsonValueKind.Object)
        {
            throw new LineFormatException("'pullRequest' is missing or is not an object");
        }

        return new PullRequestRef(
            RequiredNumber(pullRequest, "id"),
            RequiredText(pullRequest, "url"),
            OptionalText(pullRequest, "title") ?? string.Empty,
            OptionalText(pullRequest, "sourceBranch") ?? string.Empty,
            OptionalText(pullRequest, "targetBranch") ?? string.Empty);
    }

    private static string RequiredText(JsonElement element, string name) =>
        OptionalText(element, name) is { Length: > 0 } text
            ? text
            : throw new LineFormatException($"'{name}' is missing or is not text");

    private static string? OptionalText(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int RequiredNumber(JsonElement element, string name) =>
        OptionalNumber(element, name) ?? throw new LineFormatException($"'{name}' is missing or is not a whole number");

    private static int? OptionalNumber(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out int number)
            ? number
            : null;

    private static DateTimeOffset? OptionalTime(JsonElement element, string name) =>
        OptionalText(element, name) is { } text
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time)
            ? time.ToUniversalTime()
            : null;

    private static T Choice<T>(JsonElement element, string name, params (string Word, T Value)[] choices)
    {
        string word = RequiredText(element, name);

        foreach ((string candidate, T value) in choices)
        {
            if (string.Equals(candidate, word, StringComparison.Ordinal))
            {
                return value;
            }
        }

        throw new LineFormatException(
            $"'{name}' is '{word}', which is not one of {string.Join(", ", choices.Select(choice => choice.Word))}");
    }

    private sealed class LineFormatException(string message) : Exception(message);
}
