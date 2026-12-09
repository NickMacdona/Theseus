using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;

namespace Theseus.Core.Lineage;

/// <summary>Where the calling card came from, what was forked from it, and its own checkpoints. Facts only.</summary>
public sealed class LineageTool : IMcpTool
{
    public const string ToolName = "lineage";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly LineageStore _store;
    private readonly ICardDirectory _cards;

    public LineageTool(LineageStore store, ICardDirectory cards)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(cards);

        _store = store;
        _cards = cards;
    }

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "This card's lineage: the card it was forked from and the checkpoint that fork followed, the cards forked from it with the state of their sessions, and its own recorded checkpoints.",
        new JsonObject());

    /// <inheritdoc />
    public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);

        CardLineage lineage = await _store.ReadAsync(session.WorkstreamKey, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<NoteCard> cards = await _cards.CardsAsync(cancellationToken).ConfigureAwait(false);

        NoteCard? Find(string key) =>
            cards.FirstOrDefault(card => !card.IsArchived && string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase));

        JsonObject result = new()
        {
            ["card"] = session.WorkstreamKey,
            ["title"] = session.WorkstreamTitle,
            ["parent"] = lineage.Origin is { } origin
                ? new JsonObject
                {
                    ["card"] = origin.ParentKey,
                    ["title"] = Find(origin.ParentKey)?.Title ?? origin.ParentTitle,
                    ["session"] = Find(origin.ParentKey) is { } parent ? NoteCard.Describe(parent.Session) : LineageTree.Gone,
                    ["forkedAtUtc"] = origin.ForkedUtc.ToString("O"),
                    ["role"] = origin.Role,
                    ["checkpoint"] = origin.CheckpointId is null
                        ? null
                        : new JsonObject
                        {
                            ["id"] = origin.CheckpointId,
                            ["name"] = origin.CheckpointName,
                            ["parentTurnsAfterIt"] = origin.ParentTurnsSinceCheckpoint,
                        },
                }
                : null,
            ["children"] = new JsonArray([.. lineage.Children.Select(child => (JsonNode?)new JsonObject
            {
                ["card"] = child.Key,
                ["title"] = Find(child.Key)?.Title ?? child.Title,
                ["session"] = Find(child.Key) is { } card ? NoteCard.Describe(card.Session) : LineageTree.Gone,
                ["forkedAtUtc"] = child.ForkedUtc.ToString("O"),
            })]),
            ["checkpoints"] = new JsonArray([.. lineage.Checkpoints.OrderBy(checkpoint => checkpoint.AtUtc).Select(checkpoint => (JsonNode?)new JsonObject
            {
                ["id"] = checkpoint.Id,
                ["name"] = checkpoint.Name,
                ["kind"] = checkpoint.Kind == CheckpointKind.Compaction ? "compaction" : "owner",
                ["atUtc"] = checkpoint.AtUtc.ToString("O"),
                ["turns"] = checkpoint.Turns,
                ["contextTokens"] = checkpoint.ContextTokens,
                ["summaryPath"] = checkpoint.SummaryPath,
            })]),
        };

        return McpToolContent.Result(result.ToJsonString(Indented));
    }
}
