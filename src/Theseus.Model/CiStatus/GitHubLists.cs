using System.Globalization;
using System.Text.Json;

namespace Theseus.Model.CiStatus;

/// <summary>Reads GitHub's open pull request list and workflow run list, as the REST API returns them.</summary>
public static class GitHubLists
{
    /// <summary>The open pull requests in a list; an entry missing what the card needs is skipped.</summary>
    public static IReadOnlyList<OpenPullRequest> PullRequests(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<OpenPullRequest> found = new List<OpenPullRequest>();

        foreach (JsonElement pull in document.RootElement.EnumerateArray())
        {
            if (pull.ValueKind == JsonValueKind.Object
                && pull.TryGetProperty("number", out JsonElement number) && number.ValueKind == JsonValueKind.Number
                && number.TryGetInt32(out int value)
                && Page(pull) is { } url
                && pull.TryGetProperty("head", out JsonElement head) && head.ValueKind == JsonValueKind.Object
                && Text(head, "ref") is { } branch)
            {
                string? headRepository = head.TryGetProperty("repo", out JsonElement repo) && repo.ValueKind == JsonValueKind.Object
                    ? Text(repo, "full_name")
                    : null;

                found.Add(new OpenPullRequest(value, Text(pull, "title") ?? string.Empty, branch, headRepository,
                    pull.TryGetProperty("draft", out JsonElement draft) && draft.ValueKind == JsonValueKind.True, url));
            }
        }

        return found;
    }

    /// <summary>The runs in a run list; an entry missing what the card needs is skipped.</summary>
    public static IReadOnlyList<CiRun> Runs(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("workflow_runs", out JsonElement runs) || runs.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<CiRun> found = new List<CiRun>();

        foreach (JsonElement run in runs.EnumerateArray())
        {
            if (run.ValueKind == JsonValueKind.Object
                && Text(run, "head_branch") is { } branch && Text(run, "status") is { } status
                && Page(run) is { } url && Time(run, "created_at") is { } created)
            {
                found.Add(new CiRun(branch, status, Text(run, "conclusion"), url, created, Time(run, "run_started_at"),
                    Time(run, "updated_at") ?? created));
            }
        }

        return found;
    }

    // A row opens its address in the browser, so only a github.com page is taken (review nit).
    private static string? Page(JsonElement element) =>
        Text(element, "html_url") is { } url && url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) ? url : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateTimeOffset? Time(JsonElement element, string name) =>
        Text(element, name) is { } text
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time)
            ? time
            : null;
}
