using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Refresh;

namespace Theseus.Core.Notes;

/// <summary>The three tools that let sessions find each other's cards and pass notes between them.</summary>
public static class NoteTools
{
    public const string ListCards = "list_cards";
    public const string SendNote = "send_note";
    public const string ReadNotes = "read_notes";

    /// <summary>How many notes read_notes returns at most.</summary>
    public const int ReadLimit = 50;

    internal static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(
        ICardDirectory directory, NoteSender sender, NoteHistory history, IRefreshRequests refresh) =>
    [
        new ListCardsTool(directory),
        new SendNoteTool(directory, sender, refresh),
        new ReadNotesTool(directory, history),
    ];

    internal static async Task<NoteCard> CallerAsync(ICardDirectory directory, McpSession session, CancellationToken cancellationToken)
    {
        IReadOnlyList<NoteCard> cards = await directory.CardsAsync(cancellationToken).ConfigureAwait(false);

        return cards.FirstOrDefault(card => string.Equals(card.Key, session.WorkstreamKey, StringComparison.OrdinalIgnoreCase))
               ?? new NoteCard(session.WorkstreamKey, session.WorkstreamTitle, string.Empty, null, false, session.SessionId,
                   CardSessionState.Working);
    }

    internal static JsonObject Card(NoteCard card) => new()
    {
        ["key"] = card.Key,
        ["title"] = card.Title,
        ["stage"] = card.Stage,
        ["area"] = card.Area,
        ["archived"] = card.IsArchived,
        ["session"] = NoteCard.Describe(card.Session),
    };
}

internal sealed class ListCardsTool(ICardDirectory directory) : IMcpTool
{
    public string Name => NoteTools.ListCards;

    public JsonObject Descriptor => McpToolContent.Descriptor(Name,
        "The cards on the board: key, title, stage (lane), area, whether the card is archived, and its live session's state "
        + "(working, idle, waiting on the owner, or none). Archived cards are left out unless includeArchived is true.",
        new JsonObject
        {
            ["includeArchived"] = new JsonObject
            {
                ["type"] = "boolean",
                ["description"] = "Include archived cards.",
            },
        });

    public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        bool archived = arguments["includeArchived"] is JsonValue value
                        && (value.TryGetValue(out bool flag) ? flag : string.Equals(McpToolContent.Text(value), "true", StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<NoteCard> cards = await directory.CardsAsync(cancellationToken).ConfigureAwait(false);

        return McpToolContent.Result(new JsonObject
        {
            ["you"] = session.WorkstreamKey,
            ["cards"] = new JsonArray([.. cards
                .Where(card => archived || !card.IsArchived)
                .Select(card => (JsonNode?)NoteTools.Card(card))]),
        }.ToJsonString(NoteTools.Indented));
    }
}

internal sealed class SendNoteTool(ICardDirectory directory, NoteSender sender, IRefreshRequests refresh) : IMcpTool
{
    public string Name => NoteTools.SendNote;

    public JsonObject Descriptor => McpToolContent.Descriptor(Name,
        "Sends a note from this session's card to another card. The note is queued in that card's mailbox and handed to "
        + "the card's session at its next tool call, prompt or start, prefixed with this card's title and key. "
        + $"A note longer than the mailbox's {SessionMessage.MaxTextLength} characters is written to a file and the message names the file. "
        + "Returns the note's message id.",
        new JsonObject
        {
            ["to"] = McpToolContent.Property("The receiving card's key, or its exact title (case is ignored)."),
            ["text"] = McpToolContent.Property($"The note, at most {NoteMessages.MaxLength} characters."),
        },
        "to", "text");

    public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        IReadOnlyList<NoteCard> cards = await directory.CardsAsync(cancellationToken).ConfigureAwait(false);
        CardResolution resolution = CardResolution.Resolve(cards, McpToolContent.Text(arguments["to"]));

        if (resolution.Card is not { } to)
        {
            return McpToolContent.Result(resolution.Error!, isError: true);
        }

        NoteCard from = await NoteTools.CallerAsync(directory, session, cancellationToken).ConfigureAwait(false);
        string? text = McpToolContent.Text(arguments["text"]);

        if (NoteMessages.Refusal(from, to, text) is { } refusal)
        {
            return McpToolContent.Result(refusal, isError: true);
        }

        SentNote sent = await sender.SendAsync(from, to, text!, cancellationToken).ConfigureAwait(false);
        refresh.Request($"a note was sent to {to.Key}");

        return McpToolContent.Result(new JsonObject
        {
            ["messageId"] = sent.MessageId,
            ["state"] = "queued",
            ["to"] = NoteTools.Card(to),
            ["file"] = sent.Pointer,
        }.ToJsonString(NoteTools.Indented));
    }
}

internal sealed class ReadNotesTool(ICardDirectory directory, NoteHistory history) : IMcpTool
{
    public string Name => NoteTools.ReadNotes;

    public JsonObject Descriptor => McpToolContent.Descriptor(Name,
        $"The notes this session's card has sent and received, newest first, at most {NoteTools.ReadLimit}, each with its "
        + "delivery state: queued, handed (given to the receiving session by a hook), seen (read back from that session's "
        + "transcript), or gone (expired, withdrawn or closed).",
        new JsonObject
        {
            ["since"] = McpToolContent.Property("An ISO 8601 time; notes older than it are left out."),
        });

    public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        DateTimeOffset? since = null;

        if (McpToolContent.Text(arguments["since"]) is { Length: > 0 } sinceText)
        {
            if (!DateTimeOffset.TryParse(sinceText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed))
            {
                return McpToolContent.Result($"'{sinceText}' is not an ISO 8601 time, such as 2030-01-02T09:00:00Z.", isError: true);
            }

            since = parsed;
        }

        IReadOnlyList<NoteCard> cards = await directory.CardsAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<NoteEntry> notes = await history.ReadAsync(session.WorkstreamKey, since, NoteTools.ReadLimit, cancellationToken)
            .ConfigureAwait(false);

        return McpToolContent.Result(new JsonObject
        {
            ["card"] = session.WorkstreamKey,
            ["notes"] = new JsonArray([.. notes.Select(note => (JsonNode?)Note(note, cards))]),
        }.ToJsonString(NoteTools.Indented));
    }

    private static JsonObject Note(NoteEntry note, IReadOnlyList<NoteCard> cards)
    {
        NoteCard? other = note.CounterpartKey is { } key
            ? cards.FirstOrDefault(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase))
            : null;

        return new JsonObject
        {
            ["messageId"] = note.MessageId,
            ["direction"] = note.Sent ? "sent" : "received",
            [note.Sent ? "to" : "from"] = note.CounterpartKey ?? "owner",
            ["title"] = other?.Title,
            ["at"] = note.AtUtc.ToString("O", CultureInfo.InvariantCulture),
            ["state"] = note.Delivery.Word(),
            ["hookEvent"] = note.Delivery.HookEvent,
            ["stateAt"] = note.Delivery.AtUtc?.ToString("O", CultureInfo.InvariantCulture),
            ["text"] = note.Text,
        };
    }
}
