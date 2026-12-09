using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mcp;

namespace Theseus.Core.Inbox;

/// <summary>The session's side of the inbox, one tool each. Every call is about the calling session's own card.</summary>
public static class InboxTools
{
    public const string AskOwner = "ask_owner";
    public const string HumanStep = "human_step";
    public const string Status = "inbox_status";
    public const string Withdraw = "withdraw_inbox_item";

    /// <summary>Closed items listed by <see cref="Status"/> without an id, newest first.</summary>
    public const int RecentlyClosed = 5;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(InboxService service) =>
    [
        new AskOwnerTool(service),
        new HumanStepTool(service),
        new StatusTool(service),
        new WithdrawTool(service),
    ];

    public static JsonObject Describe(InboxItem item)
    {
        JsonObject described = new()
        {
            ["id"] = item.Id,
            ["kind"] = item.Kind == InboxItemKind.Question ? "question" : "step",
            ["state"] = CardInbox.Describe(item.State),
            ["text"] = item.Text,
            ["askedCount"] = item.AskedCount,
            ["createdUtc"] = item.CreatedUtc,
        };

        if (item.Options.Count > 0)
        {
            described["options"] = new JsonArray([.. item.Options.Select(option => (JsonNode?)option)]);
        }

        if (!item.IsOpen)
        {
            described["closedUtc"] = item.ClosedUtc;
            described["closedBy"] = item.ClosedBy == InboxClosedBy.Session ? "session" : "owner";
            described[item.Kind == InboxItemKind.Question ? "answer" : "note"] = item.Answer;
        }

        return described;
    }

    private static JsonObject Json(JsonObject result) => McpToolContent.Result(result.ToJsonString(Indented));

    private static JsonObject Recorded(InboxAdded added) => Json(new JsonObject
    {
        ["id"] = added.Item.Id,
        ["state"] = CardInbox.Describe(added.Item.State),
        ["recorded"] = true,
        ["matchedOpenItem"] = added.AlreadyOpen,
        ["askedCount"] = added.Item.AskedCount,
    });

    private static JsonObject Closed(InboxOutcome outcome) => outcome.Item is { } item
        ? Json(Describe(item))
        : McpToolContent.Result(outcome.Refusal!, isError: true);

    private sealed class AskOwnerTool(InboxService service) : IMcpTool
    {
        public string Name => AskOwner;

        public JsonObject Descriptor => McpToolContent.Descriptor(AskOwner,
            "Records a question for the board's owner on this session's card and returns at once with the item's id and "
            + "state; it does not wait for the answer. The answer is delivered later as a message beginning "
            + "\"Answer to inbox item <id>\". A question whose text matches one already open on this card returns that item.",
            new JsonObject
            {
                ["question"] = McpToolContent.Property("The question, in full."),
                ["options"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject { ["type"] = "string" },
                    ["description"] = $"Up to {InboxText.MaxOptions} short answers the owner can pick with one click, each at most {InboxText.MaxOptionLength} characters.",
                },
            },
            "question");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (!TryOptions(arguments["options"], out IReadOnlyList<string> options))
            {
                return McpToolContent.Result("options must be an array of strings.", isError: true);
            }

            (InboxAdded? added, string? refusal) = await service.AskAsync(session.WorkstreamKey, session.SessionId,
                McpToolContent.Text(arguments["question"]), options, cancellationToken).ConfigureAwait(false);

            return added is null ? McpToolContent.Result(refusal!, isError: true) : Recorded(added);
        }

        private static bool TryOptions(JsonNode? node, out IReadOnlyList<string> options)
        {
            options = [];

            if (node is null)
            {
                return true;
            }

            if (node is not JsonArray array)
            {
                return false;
            }

            List<string> read = [];

            foreach (JsonNode? entry in array)
            {
                if (McpToolContent.Text(entry) is not { } option)
                {
                    return false;
                }

                read.Add(option);
            }

            options = read;

            return true;
        }
    }

    private sealed class HumanStepTool(InboxService service) : IMcpTool
    {
        public string Name => HumanStep;

        public JsonObject Descriptor => McpToolContent.Descriptor(HumanStep,
            "Records, on this session's card, a step only a person can carry out, and returns at once with the item's id. "
            + "When the owner marks it done or drops it, a message saying so is delivered later.",
            new JsonObject { ["description"] = McpToolContent.Property("What the person has to do, in full.") },
            "description");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            (InboxAdded? added, string? refusal) = await service.AddStepAsync(session.WorkstreamKey, session.SessionId,
                McpToolContent.Text(arguments["description"]), cancellationToken).ConfigureAwait(false);

            return added is null ? McpToolContent.Result(refusal!, isError: true) : Recorded(added);
        }
    }

    private sealed class StatusTool(InboxService service) : IMcpTool
    {
        public string Name => Status;

        public JsonObject Descriptor => McpToolContent.Descriptor(Status,
            "Lists the open inbox items of this session's card and its most recently closed ones with their answers or notes. "
            + "Given an id, returns that one item of this card with its state and, once it is closed, its answer or note.",
            new JsonObject { ["id"] = McpToolContent.Property("An inbox item id. Leave out to list the card's open items.") });

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            string card = session.WorkstreamKey;

            if (McpToolContent.Text(arguments["id"]) is { Length: > 0 } id)
            {
                return await service.Inbox.FindAsync(card, id, cancellationToken).ConfigureAwait(false) is { } item
                    ? Json(Describe(item))
                    : McpToolContent.Result($"There is no inbox item {id} on card {card}.", isError: true);
            }

            IReadOnlyList<InboxItem> items = await service.Inbox.ListForCardAsync(card, cancellationToken).ConfigureAwait(false);

            return Json(new JsonObject
            {
                ["card"] = card,
                ["open"] = new JsonArray([.. items.Where(item => item.IsOpen).Select(item => (JsonNode?)Describe(item))]),
                ["recentlyClosed"] = new JsonArray([.. items
                    .Where(item => !item.IsOpen)
                    .OrderByDescending(item => item.ClosedUtc)
                    .Take(RecentlyClosed)
                    .Select(item => (JsonNode?)Describe(item))]),
            });
        }
    }

    private sealed class WithdrawTool(InboxService service) : IMcpTool
    {
        public string Name => Withdraw;

        public JsonObject Descriptor => McpToolContent.Descriptor(Withdraw,
            "Closes an open inbox item of this session's card as withdrawn, which takes it off the owner's list. "
            + "Nothing is delivered for it afterwards.",
            new JsonObject { ["id"] = McpToolContent.Property("The inbox item id.") },
            "id");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (McpToolContent.Text(arguments["id"]) is not { Length: > 0 } id)
            {
                return McpToolContent.Result("id is required.", isError: true);
            }

            return Closed(await service.WithdrawAsync(session.WorkstreamKey, id, cancellationToken).ConfigureAwait(false));
        }
    }
}
