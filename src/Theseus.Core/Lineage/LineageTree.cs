using Theseus.Core.Domain;
using Theseus.Core.Notes;
using Theseus.Core.Sessions;

namespace Theseus.Core.Lineage;

/// <summary>One card in the tree of descent, at its depth. A card no longer on the board is kept, as gone.</summary>
/// <param name="State">The live state of the card's session, "gone" for a card that is no longer on the board.</param>
/// <param name="Fork">For a fork: the checkpoint it came from and the parent's turns since. Empty for a root.</param>
public sealed record LineageNode(
    string Key,
    string Title,
    int Depth,
    string State,
    bool IsGone,
    string Context,
    string Fork,
    string? Problem);

public static class LineageTree
{
    public const string Gone = "gone";

    /// <summary>
    /// The cards by descent, each parent followed by its forks. Roots are cards with forks and no
    /// parent of their own; a fork whose parent's record has gone is listed under a gone parent.
    /// </summary>
    public static IReadOnlyList<LineageNode> Build(
        IReadOnlyList<Workstream> cards,
        IReadOnlyDictionary<string, CardLineage> lineages,
        IReadOnlyList<LiveSession> live,
        Func<string?, SessionGauge?> gauge,
        long? contextWindowTokens)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(lineages);
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(gauge);

        Dictionary<string, Workstream> onBoard = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in cards.Where(card => !card.IsArchived))
        {
            onBoard.TryAdd(card.Key, card);
        }

        Dictionary<string, List<string>> childrenOf = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> hasParent = new(StringComparer.OrdinalIgnoreCase);

        void Link(string parent, string child)
        {
            if (!childrenOf.TryGetValue(parent, out List<string>? known))
            {
                known = [];
                childrenOf[parent] = known;
            }

            if (!known.Contains(child, StringComparer.OrdinalIgnoreCase))
            {
                known.Add(child);
            }

            hasParent.Add(child);
        }

        foreach (KeyValuePair<string, CardLineage> entry in lineages.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (entry.Value.Title is { } title)
            {
                titles[entry.Key] = title;
            }

            foreach (ForkChild child in entry.Value.Children.OrderBy(child => child.ForkedUtc))
            {
                Link(entry.Key, child.Key);
                titles.TryAdd(child.Key, child.Title);
            }

            if (entry.Value.Origin is { } origin)
            {
                Link(origin.ParentKey, entry.Key);
                titles.TryAdd(origin.ParentKey, origin.ParentTitle);
            }
        }

        List<LineageNode> nodes = [];
        HashSet<string> placed = new(StringComparer.OrdinalIgnoreCase);

        void Place(string key, int depth)
        {
            if (!placed.Add(key))
            {
                return;
            }

            onBoard.TryGetValue(key, out Workstream? card);
            lineages.TryGetValue(key, out CardLineage? lineage);

            string title = card?.Title ?? (titles.TryGetValue(key, out string? known) ? known : key);
            SessionGauge? own = gauge(card?.LastSessionId);

            nodes.Add(new LineageNode(
                key,
                title,
                depth,
                card is null ? Gone : NoteCard.Describe(NoteCard.From(card, live).Session),
                card is null,
                card is null ? string.Empty : LineageText.Context(own?.ContextTokens, contextWindowTokens),
                lineage?.Origin is { } origin ? ForkFacts(origin, onBoard, gauge) : string.Empty,
                lineage?.Origin is { State: ForkState.Failed or ForkState.Mismatch or ForkState.Unconfirmed } troubled ? troubled.Detail : null));

            if (childrenOf.TryGetValue(key, out List<string>? children))
            {
                foreach (string child in children)
                {
                    Place(child, depth + 1);
                }
            }
        }

        foreach (string root in childrenOf.Keys
                     .Where(key => !hasParent.Contains(key))
                     .OrderBy(key => titles.TryGetValue(key, out string? title) ? title : key, StringComparer.OrdinalIgnoreCase))
        {
            Place(root, 0);
        }

        return nodes;
    }

    /// <summary>Which checkpoint a fork was made after and how far the parent has moved on, as far as each is known.</summary>
    public static string ForkFacts(ForkOrigin origin, IReadOnlyDictionary<string, Workstream> onBoard, Func<string?, SessionGauge?> gauge)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(onBoard);
        ArgumentNullException.ThrowIfNull(gauge);

        string from = origin.CheckpointName is { } name
            ? $"forked {LineageText.Turns(origin.ParentTurnsSinceCheckpoint ?? 0)} after checkpoint \"{name}\""
            : "forked with no checkpoint recorded";

        // The count is of the session the fork was made from; a parent restarted under another session has no such count.
        return onBoard.TryGetValue(origin.ParentKey, out Workstream? parent)
               && string.Equals(parent.LastSessionId, origin.ParentSessionId, StringComparison.OrdinalIgnoreCase)
               && gauge(parent.LastSessionId) is { } now
            ? $"{from}; parent has taken {LineageText.Turns(Math.Max(0, now.Turns - origin.ParentTurnsAtFork))} since"
            : from;
    }
}
