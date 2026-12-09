using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Refresh;

namespace Theseus.Core.Links;

/// <summary>The three tools a session uses to mark its card blocked, take a mark back, and read its links.</summary>
public static class LinkTools
{
    public const string BlockOn = "block_on";

    public const string Unblock = "unblock";

    public const string Blockers = "blockers";

    public const int MaxUrlLength = 500;

    public const int ClosedShown = 10;

    public static readonly TimeSpan RecentFor = TimeSpan.FromDays(7);

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(LinkBook book, ICardDirectory directory, IRefreshRequests refresh, Func<DateTimeOffset> now) =>
    [
        new BlockOnTool(book, directory, refresh),
        new UnblockTool(book, refresh),
        new BlockersTool(book, now),
    ];

    /// <summary>The blocker a session named: a pull request when it is a web address, otherwise a card.</summary>
    public static async Task<(LinkBlocker? Blocker, string? Refusal)> ParseAsync(
        string? named, ICardDirectory directory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);

        string text = named?.Trim() ?? string.Empty;

        if (text.Length == 0)
        {
            return (null, "blocker is required: a card key, a card's exact title, or a pull request's web address.");
        }

        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return text.Length <= MaxUrlLength && Uri.TryCreate(text, UriKind.Absolute, out Uri? _)
                ? (LinkBlocker.PullRequest(text), null)
                : (null, $"'{(text.Length > 80 ? text[..80] + "..." : text)}' is not a web address of at most {MaxUrlLength} characters.");
        }

        CardResolution resolution = CardResolution.Resolve(await directory.CardsAsync(cancellationToken).ConfigureAwait(false), text);

        return resolution.Card is { } card ? (LinkBlocker.Card(card.Key, card.Title), null) : (null, resolution.Error);
    }

    public static JsonObject Link(LinkView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        BlockLink link = view.Link;
        JsonArray pullRequests = [];

        foreach (PullRequestRecord record in view.Reading.Records)
        {
            pullRequests.Add(new JsonObject
            {
                ["id"] = record.State.PullRequest.Id,
                ["repo"] = record.State.Repo,
                ["title"] = record.State.PullRequest.Title,
                ["url"] = record.State.PullRequest.Url,
                ["status"] = PullRequestView.Word(record.State.Status),
            });
        }

        foreach (string url in view.Reading.Unseen)
        {
            pullRequests.Add(new JsonObject { ["url"] = url, ["status"] = "not seen yet" });
        }

        JsonObject json = new()
        {
            ["id"] = link.Id,
            ["state"] = link.State.ToString().ToLowerInvariant(),
            ["blocker"] = link.Blocker.IsCard
                ? new JsonObject { ["kind"] = "card", ["key"] = link.Blocker.Target, ["title"] = link.Blocker.Title }
                : new JsonObject { ["kind"] = "pull request", ["url"] = link.Blocker.Target },
            ["reason"] = link.Reason,
            ["madeBy"] = link.MadeBySession is { } session ? $"session {session}" : "owner",
            ["madeAt"] = link.MadeUtc.ToString("O", CultureInfo.InvariantCulture),
            ["pullRequests"] = pullRequests,
            ["heldBy"] = new JsonArray([.. view.BlockingCards.Select(card => (JsonNode?)card)]),
        };

        if (view.BlockerAbandoned)
        {
            json["blockerAbandoned"] = true;
        }

        if (link.WatchAdded && link.IsOpen)
        {
            json["watching"] = "This card watches the pull request because of this link, and stops when the link closes.";
        }

        if (!view.Watched && link.IsOpen)
        {
            json["unwatched"] = "No card watches this pull request, so no event source reports it.";
        }

        if (link.ClosedUtc is { } closed)
        {
            json["closedAt"] = closed.ToString("O", CultureInfo.InvariantCulture);
            json["closedBy"] = link.Closure?.Text;
        }

        return json;
    }

    private static JsonArray Array(IEnumerable<LinkView> views) => new([.. views.Select(view => (JsonNode?)Link(view))]);

    private static JsonObject Result(JsonObject content) => McpToolContent.Result(content.ToJsonString(Indented));

    private sealed class BlockOnTool(LinkBook book, ICardDirectory directory, IRefreshRequests refresh) : IMcpTool
    {
        public string Name => BlockOn;

        public JsonObject Descriptor => McpToolContent.Descriptor(BlockOn,
            "Marks this session's card as blocked by another card (every pull request that card watches) or by one pull request. "
            + "Blocking on a pull request also has this card watch it for as long as the link is open. "
            + "The link clears by itself when the blocking pull request merges, or when every pull request the blocking card watches has merged, "
            + "and the card's sessions are then sent a message saying so. A blocking pull request that is abandoned leaves the link open. "
            + "Returns the link's id and state (open, or cleared when the blocker has already merged) and the card's open blockers.",
            new JsonObject
            {
                ["blocker"] = McpToolContent.Property("A card's key, a card's exact title (case is ignored), or a pull request's web address."),
                ["reason"] = McpToolContent.Property($"Why the card waits on it, at most {LinkBook.MaxReasonLength} characters."),
            },
            "blocker");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            (LinkBlocker? blocker, string? refusal) = await ParseAsync(McpToolContent.Text(arguments["blocker"]), directory, cancellationToken)
                .ConfigureAwait(false);

            if (blocker is null)
            {
                return McpToolContent.Result(refusal!, isError: true);
            }

            IReadOnlyList<NoteCard> cards = await directory.CardsAsync(cancellationToken).ConfigureAwait(false);
            string title = cards.FirstOrDefault(card => string.Equals(card.Key, session.WorkstreamKey, StringComparison.OrdinalIgnoreCase))?.Title
                           ?? session.WorkstreamTitle;
            LinkOutcome outcome = await book.LinkAsync(
                new LinkRequest(session.WorkstreamKey, title, blocker, McpToolContent.Text(arguments["reason"]), session.SessionId),
                cancellationToken).ConfigureAwait(false);

            if (outcome.Link is not { } link)
            {
                return McpToolContent.Result(outcome.Refusal!, isError: true);
            }

            refresh.Request($"a link was made on {session.WorkstreamKey}");

            LinkSnapshot snapshot = await book.SnapshotAsync(cancellationToken).ConfigureAwait(false);

            return Result(new JsonObject
            {
                ["card"] = session.WorkstreamKey,
                ["link"] = Link(snapshot.Links.Single(view => view.Link.Id == link.Id)),
                ["alreadyLinked"] = outcome.AlreadyLinked,
                ["openBlockers"] = Array(snapshot.OpenOn(session.WorkstreamKey)),
            });
        }
    }

    private sealed class UnblockTool(LinkBook book, IRefreshRequests refresh) : IMcpTool
    {
        public string Name => Unblock;

        public JsonObject Descriptor => McpToolContent.Descriptor(Unblock,
            "Withdraws an open link on this session's card that one of the card's sessions made. A link the owner made stays. "
            + "Returns the withdrawn link and the card's open blockers.",
            new JsonObject { ["id"] = McpToolContent.Property("The link's id, as block_on or blockers returned it.") },
            "id");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (McpToolContent.Text(arguments["id"]) is not { Length: > 0 } id || string.IsNullOrWhiteSpace(id))
            {
                return McpToolContent.Result("id is required: the link's id.", isError: true);
            }

            LinkOutcome outcome = await book.WithdrawAsync(id, new LinkActor(session.WorkstreamKey, session.SessionId), cancellationToken)
                .ConfigureAwait(false);

            if (outcome.Link is not { } link)
            {
                return McpToolContent.Result(outcome.Refusal!, isError: true);
            }

            refresh.Request($"a link was withdrawn on {session.WorkstreamKey}");

            LinkSnapshot snapshot = await book.SnapshotAsync(cancellationToken).ConfigureAwait(false);

            return Result(new JsonObject
            {
                ["card"] = session.WorkstreamKey,
                ["link"] = Link(snapshot.Links.Single(view => view.Link.Id == link.Id)),
                ["openBlockers"] = Array(snapshot.OpenOn(session.WorkstreamKey)),
            });
        }
    }

    private sealed class BlockersTool(LinkBook book, Func<DateTimeOffset> now) : IMcpTool
    {
        public string Name => Blockers;

        public JsonObject Descriptor => McpToolContent.Descriptor(Blockers,
            "This session's card's links: what blocks it now, each with its blocking pull requests and their state; the links that "
            + $"cleared or were withdrawn in the last {RecentFor.TotalDays:F0} days (at most {ClosedShown}) and what closed them; "
            + "and the open links of other cards that this card holds the blocker of.",
            new JsonObject());

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            LinkSnapshot snapshot = await book.SnapshotAsync(cancellationToken).ConfigureAwait(false);
            JsonArray blocks = [];

            foreach (LinkView view in snapshot.Blocks(session.WorkstreamKey))
            {
                blocks.Add(new JsonObject
                {
                    ["link"] = view.Link.Id,
                    ["card"] = view.Link.Card,
                    ["title"] = view.Link.CardTitle,
                    ["via"] = view.Link.Blocker.IsCard ? "card" : "pull request",
                    ["pullRequest"] = view.Link.Blocker.IsCard ? null : view.Link.Blocker.Target,
                    ["reason"] = view.Link.Reason,
                });
            }

            return Result(new JsonObject
            {
                ["card"] = session.WorkstreamKey,
                ["blockedBy"] = Array(snapshot.OpenOn(session.WorkstreamKey)),
                ["recentlyClosed"] = Array(snapshot.ClosedOn(session.WorkstreamKey, now() - RecentFor).Take(ClosedShown)),
                ["blocks"] = blocks,
            });
        }
    }
}
