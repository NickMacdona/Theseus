using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Mcp;

namespace Theseus.Core.Locks;

/// <summary>The session's side of the locks, one tool each. Every call acts for the calling session's own card.</summary>
public static class LockTools
{
    public const string Claim = "claim_lock";
    public const string Release = "release_lock";
    public const string Status = "lock_status";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(ILocks locks, ISystemClock clock, TimeZoneInfo zone) =>
    [
        new ClaimTool(locks),
        new ReleaseTool(locks),
        new StatusTool(locks, clock, zone),
    ];

    private static JsonObject NameProperty(IReadOnlyList<string> names) =>
        McpToolContent.Property($"The lock's name. The locks are: {string.Join(", ", names)}.");

    private static JsonObject Result(LockOutcome outcome) => McpToolContent.Result(outcome.Text, isError: !outcome.Succeeded);

    private sealed class ClaimTool(ILocks locks) : IMcpTool
    {
        public string Name => Claim;

        public JsonObject Descriptor => McpToolContent.Descriptor(Claim,
            "Takes the named lock for this session's card if it is free, and returns at once. If another card holds it, "
            + "this card is added to its waiting list once, and the result names the holder and this card's place in the list; "
            + "when the lock comes to this card, a message beginning \"Lock <name> is now held by this card\" is delivered.",
            new JsonObject { ["name"] = NameProperty(locks.Names) },
            "name");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken) =>
            Result(await locks.ClaimAsync(McpToolContent.Text(arguments["name"]) ?? string.Empty,
                new LockCard(session.WorkstreamKey, session.WorkstreamTitle), session.SessionId, cancellationToken).ConfigureAwait(false));
    }

    private sealed class ReleaseTool(ILocks locks) : IMcpTool
    {
        public string Name => Release;

        public JsonObject Descriptor => McpToolContent.Descriptor(Release,
            "Releases the named lock held by this session's card; the first card in its waiting list then holds it. "
            + "For a card that is only waiting for the lock, takes the card off the waiting list. "
            + "A lock held by another card is not released.",
            new JsonObject { ["name"] = NameProperty(locks.Names) },
            "name");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken) =>
            Result(await locks.ReleaseAsync(McpToolContent.Text(arguments["name"]) ?? string.Empty, session.WorkstreamKey, cancellationToken)
                .ConfigureAwait(false));
    }

    private sealed class StatusTool(ILocks locks, ISystemClock clock, TimeZoneInfo zone) : IMcpTool
    {
        public string Name => Status;

        public JsonObject Descriptor => McpToolContent.Descriptor(Status,
            "Lists every lock, or only the named one, with the card holding it, since when, and the cards waiting for it in order.",
            new JsonObject { ["name"] = McpToolContent.Property("A lock's name. Leave out to list every lock.") });

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            string? name = McpToolContent.Text(arguments["name"]);

            if (name is { Length: > 0 } && !locks.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return McpToolContent.Result(LockText.Unknown(name, locks.Names), isError: true);
            }

            IReadOnlyList<LockState> states = await locks.ListAsync(cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = clock.UtcNow;

            return McpToolContent.Result(new JsonObject
            {
                ["locks"] = new JsonArray([.. states
                    .Where(state => name is not { Length: > 0 } || string.Equals(state.Name, name, StringComparison.OrdinalIgnoreCase))
                    .Select(state => (JsonNode?)Describe(state, session.WorkstreamKey, now))]),
            }.ToJsonString(Indented));
        }

        private JsonObject Describe(LockState state, string card, DateTimeOffset now) => new()
        {
            ["name"] = state.Name,
            ["state"] = state.Holder is null ? "free" : "held",
            ["holder"] = state.Holder is { } holder
                ? new JsonObject
                {
                    ["card"] = holder.CardKey,
                    ["title"] = holder.CardTitle,
                    ["since"] = LockText.When(holder.SinceUtc, now, zone),
                    ["sinceUtc"] = holder.SinceUtc,
                }
                : null,
            ["heldByThisCard"] = state.IsHeldBy(card),
            ["waiting"] = new JsonArray([.. state.Waiting.Select((waiter, index) => (JsonNode?)new JsonObject
            {
                ["position"] = index + 1,
                ["card"] = waiter.CardKey,
                ["title"] = waiter.CardTitle,
                ["askedUtc"] = waiter.AskedUtc,
            })]),
        };
    }
}
