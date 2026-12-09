namespace Theseus.Core.Links;

/// <summary>A card with open blockers. A record, so an unchanged badge is not redrawn.</summary>
public sealed record BlockedByBadge(int Count, bool Abandoned, string ToolTip)
{
    public string Text => Abandoned ? $"blocked by {Count}, blocker abandoned" : $"blocked by {Count}";
}

/// <summary>A card whose last blocker cleared, until one of its sessions takes the turn that hands it the news.</summary>
public sealed record ReadyBadge(string ToolTip)
{
    public string Text => "ready";
}

/// <summary>A card holding the blocker of other cards' open links.</summary>
public sealed record BlocksBadge(int Count, string ToolTip)
{
    public string Text => $"blocks {Count}";
}

public sealed record CardLinkBadges(BlockedByBadge? Blocked, ReadyBadge? Ready, BlocksBadge? Blocks)
{
    public static CardLinkBadges None { get; } = new(null, null, null);
}

public static class LinkBadges
{
    public const string BlockedSlot = "links.blocked";

    public const string ReadySlot = "links.ready";

    public const string BlocksSlot = "links.blocks";

    /// <param name="pendingMessages">The ids of the messages still waiting in the card's mailbox.</param>
    public static CardLinkBadges For(LinkSnapshot snapshot, string card, IReadOnlySet<string> pendingMessages)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(pendingMessages);

        IReadOnlyList<LinkView> open = snapshot.OpenOn(card);
        IReadOnlyList<LinkView> blocks = snapshot.Blocks(card);

        BlockedByBadge? blocked = open.Count == 0
            ? null
            : new BlockedByBadge(open.Count, open.Any(view => view.BlockerAbandoned),
                "Blocked by " + string.Join("; ", open.Select(view => LinkTexts.Blocker(view.Link.Blocker, Single(view)))));

        LinkView? told = open.Count > 0
            ? null
            : snapshot.ClosedOn(card, DateTimeOffset.MinValue)
                .FirstOrDefault(view => view.Link is { State: LinkState.Cleared, ClearedMessageId: { } id } && pendingMessages.Contains(id));

        ReadyBadge? ready = told is null
            ? null
            : new ReadyBadge($"Its last blocker cleared: {told.Link.Closure?.Text}. The news waits for the card's next session turn.");

        BlocksBadge? holding = blocks.Count == 0
            ? null
            : new BlocksBadge(blocks.Count,
                "Blocks " + string.Join("; ", blocks.Select(view => LinkTexts.Card(view.Link.CardTitle, view.Link.Card)).Distinct()));

        return new CardLinkBadges(blocked, ready, holding);
    }

    private static Events.PullRequestRecord? Single(LinkView view) =>
        view.Link.Blocker.IsCard ? null : view.Reading.Records.FirstOrDefault();
}
