using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mcp;

namespace Theseus.Core.Events;

/// <summary>The two tools a session uses to add to and take from its card's watch list.</summary>
public static class WatchPullRequestTools
{
    public const string WatchName = "watch_pull_request";

    public const string UnwatchName = "unwatch_pull_request";

    public const int MaxUrlLength = 500;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(CardWatchStore store, WatchBook book, IPullRequestFeed feed) =>
        [new WatchTool(store, book, feed), new UnwatchTool(store, book)];

    private static JsonObject UrlProperty() => new()
    {
        ["url"] = McpToolContent.Property("The pull request's web address."),
    };

    /// <summary>The address as given, or null with the reason it cannot be watched.</summary>
    private static string? Url(JsonObject arguments, out string refusal)
    {
        string? url = McpToolContent.Text(arguments["url"])?.Trim();

        if (string.IsNullOrEmpty(url))
        {
            refusal = "url is required: the pull request's web address.";

            return null;
        }

        if (url.Length > MaxUrlLength
            || !Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed)
            || parsed.Scheme is not ("http" or "https"))
        {
            refusal = $"'{(url.Length > 80 ? url[..80] + "..." : url)}' is not a web address of at most {MaxUrlLength} characters.";

            return null;
        }

        refusal = string.Empty;

        return url;
    }

    private static JsonObject Result(JsonObject content) => McpToolContent.Result(content.ToJsonString(Indented));

    private sealed class WatchTool(CardWatchStore store, WatchBook book, IPullRequestFeed feed) : IMcpTool
    {
        public string Name => WatchName;

        public JsonObject Descriptor => McpToolContent.Descriptor(WatchName,
            "Adds a pull request to the list this session's workstream watches, and returns what is currently known about it. "
            + "A watched pull request's merge, abandonment, target branch movement and build check results are delivered to the workstream's sessions as they happen.",
            UrlProperty(), "url");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (Url(arguments, out string refusal) is not { } url)
            {
                return McpToolContent.Result(refusal, isError: true);
            }

            bool added = await store.WatchAsync(session.WorkstreamKey, url, cancellationToken).ConfigureAwait(false);

            book.Registered(session.WorkstreamKey);

            PullRequestRecord? record = await feed.FindAsync(url, cancellationToken).ConfigureAwait(false);

            return Result(new JsonObject
            {
                ["pullRequest"] = url,
                ["workstream"] = session.WorkstreamKey,
                ["watching"] = true,
                ["alreadyWatched"] = !added,
                ["known"] = record is null ? "not seen yet" : PullRequestView.Facts(record),
            });
        }
    }

    private sealed class UnwatchTool(CardWatchStore store, WatchBook book) : IMcpTool
    {
        public string Name => UnwatchName;

        public JsonObject Descriptor => McpToolContent.Descriptor(UnwatchName,
            "Removes a pull request from the list this session's workstream watches. "
            + "A pull request the workstream's prompt mentions, or one opened from its branch, stays watched.",
            UrlProperty(), "url");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (Url(arguments, out string refusal) is not { } url)
            {
                return McpToolContent.Result(refusal, isError: true);
            }

            bool removed = await store.UnwatchAsync(session.WorkstreamKey, url, cancellationToken).ConfigureAwait(false);

            book.Registered(session.WorkstreamKey);

            bool still = book.Find(session.WorkstreamKey)?.PullRequests.Any(watched => PullRequestUrl.Same(watched, url)) == true;

            return Result(new JsonObject
            {
                ["pullRequest"] = url,
                ["workstream"] = session.WorkstreamKey,
                ["removed"] = removed,
                ["watching"] = still,
                ["reason"] = still ? "the workstream's prompt mentions it" : null,
            });
        }
    }
}
