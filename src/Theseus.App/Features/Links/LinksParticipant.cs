using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Links;

/// <summary>
/// The Links feature's share of a refresh. Off the UI thread it has the watch list brought up to date, settles
/// every open link against the ledger and reads the mailboxes the ready badge depends on; on it, it
/// sets each card's badges and the drawer section.
/// </summary>
internal sealed class LinksParticipant(
    LinkBook book,
    ICardWatchList watches,
    ISessionMailbox mailbox,
    LinksSectionViewModel section,
    TimeZoneInfo zone) : IRefreshParticipant
{
    public const int BlockedOrder = 100;

    public const int ReadyOrder = 101;

    public const int BlocksOrder = 102;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    public string Name => "links";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        await watches.RefreshAsync(snapshot.Cards, cancellationToken).ConfigureAwait(false);
        await book.RetainAsync([.. snapshot.Cards.Select(card => card.Key)], cancellationToken).ConfigureAwait(false);
        await book.EvaluateAsync(cancellationToken).ConfigureAwait(false);

        LinkSnapshot links = await book.SnapshotAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, CardLinkBadges> badges = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards)
        {
            bool waitsToTell = links.Links.Any(view => view.Link is { State: LinkState.Cleared, ClearedMessageId: not null }
                                                       && string.Equals(view.Link.Card, card.Key, StringComparison.OrdinalIgnoreCase));
            HashSet<string> pending = waitsToTell
                ? [.. mailbox.Pending(card.Key).Select(message => message.Id)]
                : [];

            badges[card.Key] = LinkBadges.For(links, card.Key, pending);
        }

        string? shown = section.CardKey;
        IReadOnlyList<LinkRow> blockers = shown is null ? [] : [.. links.OpenOn(shown).Select(view => LinkRow.Blocker(view, zone))];
        IReadOnlyList<LinkRow> blocks = shown is null ? [] : [.. links.Blocks(shown).Select(view => LinkRow.Blocked(view, zone))];
        IReadOnlyList<LinkRow> closed = shown is null
            ? []
            : [.. links.ClosedOn(shown, snapshot.NowUtc - LinkTools.RecentFor).Take(LinkTools.ClosedShown).Select(view => LinkRow.Blocker(view, zone))];
        IReadOnlyList<LinkCardChoice> choices =
        [
            .. snapshot.Cards
                .Where(card => !card.IsArchived)
                .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                .Select(card => new LinkCardChoice(card.Key, card.Title)),
        ];

        return surface =>
        {
            foreach ((string card, CardLinkBadges badge) in badges)
            {
                Set(surface, card, LinkBadges.BlockedSlot, BlockedOrder, badge.Blocked);
                Set(surface, card, LinkBadges.ReadySlot, ReadyOrder, badge.Ready);
                Set(surface, card, LinkBadges.BlocksSlot, BlocksOrder, badge.Blocks);
            }

            section.Show(shown, blockers, blocks, closed, choices);
        };
    }

    private static void Set(IBoardSurface surface, string card, string slot, int order, object? badge)
    {
        if (badge is null)
        {
            surface.ClearFacet(card, slot);
        }
        else
        {
            surface.SetFacet(card, CardFacet.Badge(slot, order, badge));
        }
    }
}
