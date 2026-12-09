using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Mcp;

namespace Theseus.Core.Review;

/// <summary>The review threads of the pull requests the calling session's workstream watches.</summary>
public sealed class ReviewThreadsTool : IMcpTool
{
    public const string ToolName = "review_threads";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly ReviewService _service;
    private readonly Func<string, IReadOnlySet<string>> _pending;

    /// <param name="pending">The ids of the messages still queued for a card.</param>
    public ReviewThreadsTool(ReviewService service, Func<string, IReadOnlySet<string>> pending)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(pending);

        _service = service;
        _pending = pending;
    }

    public string Name => ToolName;

    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "Returns the review threads the board holds for the pull requests this session's workstream watches, as the pull request host last reported them. "
        + "Each thread has its id, status (open or resolved), file, line and the commit it is pinned to, and its comments oldest first, each with its id, author, "
        + "whether the author is the owner, time (UTC), text, whether the board judged it to be sent by this workstream's own session, and whether it was delivered to the workstream.",
        new JsonObject
        {
            ["pull_request"] = McpToolContent.Property("Only this pull request, by its web address. Optional."),
            ["status"] = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray("open", "resolved"),
                ["description"] = "Only threads with this status. Optional.",
            },
        });

    public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(arguments);

        string? only = McpToolContent.Text(arguments["pull_request"])?.Trim();
        string? status = McpToolContent.Text(arguments["status"])?.Trim();

        if (status is { Length: > 0 } and not ("open" or "resolved"))
        {
            return McpToolContent.Result($"status is '{status}'; it must be open or resolved, or left out.", isError: true);
        }

        ReviewCardView view = (await _service.ViewsAsync([session.WorkstreamKey], _pending, cancellationToken).ConfigureAwait(false)).Single();
        List<ReviewPullRequestView> pullRequests = [.. view.PullRequests];

        if (only is { Length: > 0 })
        {
            pullRequests = [.. pullRequests.Where(pullRequest => PullRequestUrl.Same(pullRequest.Url, only))];

            if (pullRequests.Count == 0)
            {
                return McpToolContent.Result(
                    $"The board holds no review threads for {only} among the pull requests workstream {session.WorkstreamKey} watches.", isError: true);
            }
        }

        JsonArray list = [];

        foreach (ReviewPullRequestView pullRequest in pullRequests)
        {
            JsonArray threads = [];

            foreach (ReviewThreadView thread in pullRequest.Threads.Where(thread =>
                         status is not { Length: > 0 } || ReviewText.Status(thread.Status) == status))
            {
                threads.Add(Thread(thread));
            }

            list.Add(new JsonObject
            {
                ["pullRequest"] = pullRequest.Url,
                ["id"] = pullRequest.Id,
                ["title"] = pullRequest.Title,
                ["threads"] = threads,
            });
        }

        return McpToolContent.Result(new JsonObject
        {
            ["workstream"] = session.WorkstreamKey,
            ["pullRequests"] = list,
        }.ToJsonString(Indented));
    }

    private static JsonObject Thread(ReviewThreadView thread)
    {
        JsonArray comments = [];

        foreach (ReviewCommentView comment in thread.Comments)
        {
            comments.Add(new JsonObject
            {
                ["id"] = comment.Id,
                ["author"] = comment.Author,
                ["isOwner"] = comment.IsOwner,
                ["at"] = comment.AtUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["text"] = comment.Text,
                ["sentByThisSession"] = comment.Delivery == ReviewDelivery.SentBySession,
                ["delivery"] = ReviewCommentView.Word(comment.Delivery, comment.OtherCard),
            });
        }

        return new JsonObject
        {
            ["threadId"] = thread.ThreadId,
            ["status"] = ReviewText.Status(thread.Status),
            ["file"] = thread.File,
            ["line"] = thread.Line,
            ["commit"] = thread.Commit,
            ["comments"] = comments,
        };
    }
}
