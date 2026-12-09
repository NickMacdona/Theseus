using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mcp;

namespace Theseus.Core.Review;

/// <summary>
/// The session's side of board review threads: list them, reply to one, resolve one. A session
/// reaches only the threads of its own workstream, and nothing here deletes a thread or changes a
/// comment already written.
/// </summary>
public static class BoardReviewTools
{
    public const string ListName = "board_review_threads";

    public const string ReplyName = "reply_board_review_thread";

    public const string ResolveName = "resolve_board_review_thread";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <param name="queue">Where the messages sent to a card stand in its mailbox.</param>
    public static IReadOnlyList<IMcpTool> Create(BoardReviewService service, Func<string, BoardQueue> queue)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(queue);

        return [new ListTool(service, queue), new ReplyTool(service), new ResolveTool(service)];
    }

    private static JsonObject Thread(BoardThreadView thread)
    {
        JsonArray comments = [];

        foreach (BoardCommentView comment in thread.Comments)
        {
            comments.Add(new JsonObject
            {
                ["id"] = comment.Id,
                ["author"] = BoardReviewText.AuthorWord(comment.Author),
                ["at"] = comment.AtUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["text"] = comment.Text,
            });
        }

        JsonArray picked = [.. thread.Snapshot.Where(line => line.Picked).Select(line => (JsonNode?)line.Text)];

        return new JsonObject
        {
            ["id"] = thread.Id,
            ["status"] = BoardReviewText.Status(thread.Status),
            ["repository"] = thread.Repository,
            ["file"] = thread.File,
            ["oldFile"] = thread.OldFile,
            ["side"] = BoardReviewText.Side(thread.Side),
            ["startLine"] = thread.StartLine,
            ["endLine"] = thread.EndLine,
            ["commit"] = thread.Commit,
            ["position"] = thread.Position?.Word,
            ["positionDetail"] = thread.Position?.Words,
            ["movedTo"] = thread.Position is { Kind: BoardPositionKind.Moved } moved
                ? new JsonObject { ["startLine"] = moved.StartLine, ["endLine"] = moved.EndLine }
                : null,
            ["pickedLines"] = picked,
            ["mirroredTo"] = thread.Mirror is { } mirror ? mirror.ThreadUrl ?? mirror.PullRequestUrl : null,
            ["comments"] = comments,
        };
    }

    private static JsonObject Refused(BoardReviewRefusal refusal) => McpToolContent.Result(refusal.Message, isError: true);

    private sealed class ListTool(BoardReviewService service, Func<string, BoardQueue> queue) : IMcpTool
    {
        public string Name => ListName;

        public JsonObject Descriptor => McpToolContent.Descriptor(ListName,
            "Returns the review threads the owner made on the board for this session's workstream. Each thread has its id, status (open or resolved), "
            + "repository, file, side (new, or old for lines the change removes), line range, the commit its diff was read at (null when the change was not committed), "
            + "the text of the picked lines as they stood, position (current, moved with the new line range, outdated, file-gone, removed-lines or unknown), "
            + "the address it was mirrored to if it was, and its comments oldest first, each with its id, author (owner or session), time (UTC) and text.",
            new JsonObject
            {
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

            string? status = McpToolContent.Text(arguments["status"])?.Trim();

            if (status is { Length: > 0 } and not ("open" or "resolved"))
            {
                return McpToolContent.Result($"status is '{status}'; it must be open or resolved, or left out.", isError: true);
            }

            BoardCardView view = await service
                .ViewAsync(session.WorkstreamKey, queue(session.WorkstreamKey), withPositions: true, cancellationToken)
                .ConfigureAwait(false);
            JsonArray threads = [];

            foreach (BoardThreadView thread in view.Threads.Where(thread =>
                         status is not { Length: > 0 } || BoardReviewText.Status(thread.Status) == status))
            {
                threads.Add(Thread(thread));
            }

            return McpToolContent.Result(new JsonObject
            {
                ["workstream"] = session.WorkstreamKey,
                ["threads"] = threads,
            }.ToJsonString(Indented));
        }
    }

    private sealed class ReplyTool(BoardReviewService service) : IMcpTool
    {
        public string Name => ReplyName;

        public JsonObject Descriptor => McpToolContent.Descriptor(ReplyName,
            "Appends a comment from this session to one of its workstream's board review threads. The owner sees it on the board. "
            + "Returns the thread id, the new comment's id and the thread's status.",
            new JsonObject
            {
                ["thread"] = McpToolContent.Property("The thread's id, as board_review_threads lists it, for example B3."),
                ["text"] = McpToolContent.Property($"The comment. At most {BoardReviewService.MaxCommentLength} characters."),
            },
            "thread", "text");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentNullException.ThrowIfNull(arguments);

            if (McpToolContent.Text(arguments["thread"]) is not { Length: > 0 } id)
            {
                return McpToolContent.Result("thread is required: the id of a board review thread, for example B3.", isError: true);
            }

            try
            {
                BoardThread thread = await service
                    .ReplyAsync(session.WorkstreamKey, id, McpToolContent.Text(arguments["text"]) ?? string.Empty, session.SessionId, cancellationToken)
                    .ConfigureAwait(false);

                return McpToolContent.Result(new JsonObject
                {
                    ["thread"] = thread.Id,
                    ["commentId"] = thread.Comments[^1].Id,
                    ["status"] = BoardReviewText.Status(thread.Status),
                }.ToJsonString(Indented));
            }
            catch (BoardReviewRefusal refusal)
            {
                return Refused(refusal);
            }
        }
    }

    private sealed class ResolveTool(BoardReviewService service) : IMcpTool
    {
        public string Name => ResolveName;

        public JsonObject Descriptor => McpToolContent.Descriptor(ResolveName,
            "Marks one of this workstream's board review threads as resolved, with an optional closing comment from this session. "
            + "The owner sees it on the board and can reopen it. Returns the thread id, its status and the comment's id when one was given.",
            new JsonObject
            {
                ["thread"] = McpToolContent.Property("The thread's id, as board_review_threads lists it, for example B3."),
                ["text"] = McpToolContent.Property("A closing comment. Optional."),
            },
            "thread");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentNullException.ThrowIfNull(arguments);

            if (McpToolContent.Text(arguments["thread"]) is not { Length: > 0 } id)
            {
                return McpToolContent.Result("thread is required: the id of a board review thread, for example B3.", isError: true);
            }

            string? text = McpToolContent.Text(arguments["text"]);

            try
            {
                BoardThread thread = await service
                    .ResolveAsync(session.WorkstreamKey, id, BoardAuthor.Session, text, session.SessionId, cancellationToken)
                    .ConfigureAwait(false);

                return McpToolContent.Result(new JsonObject
                {
                    ["thread"] = thread.Id,
                    ["status"] = BoardReviewText.Status(thread.Status),
                    ["commentId"] = string.IsNullOrWhiteSpace(text) ? null : thread.Comments[^1].Id,
                }.ToJsonString(Indented));
            }
            catch (BoardReviewRefusal refusal)
            {
                return Refused(refusal);
            }
        }
    }
}
