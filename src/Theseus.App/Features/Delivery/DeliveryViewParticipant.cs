using Theseus.Core.Cards;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Delivery;

/// <summary>Drawn on a card that has messages no session has taken yet. A record, so an unchanged count leaves the card alone.</summary>
internal sealed record UndeliveredBadge(int Count)
{
    public string Text => $"{Count} undelivered";
}

/// <summary>
/// Counts what waits for each card and reads the full list for the card on show, off the UI
/// thread, then sets the badges and the drawer's section.
/// </summary>
internal sealed class DeliveryViewParticipant(
    DeliveryLedger ledger,
    DeliveryActions actions,
    DeliverySectionViewModel section) : IRefreshParticipant
{
    public const string Slot = "delivery.undelivered";

    public const int BadgeOrder = 50;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    public string Name => "delivery view";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        actions.Observe(snapshot);

        Dictionary<string, int> undelivered = await Task.Run(() => snapshot.Cards.ToDictionary(
            card => card.Key, card => ledger.Undelivered(card.Key, snapshot.NowUtc), StringComparer.OrdinalIgnoreCase),
            cancellationToken).ConfigureAwait(false);

        string? shown = section.ShownKey;
        IReadOnlyList<DeliveryRow>? rows = shown is null
            ? null
            : await ledger.ReadAsync(shown, snapshot.NowUtc, cancellationToken).ConfigureAwait(false);

        return surface =>
        {
            Badges(undelivered, surface);

            if (shown is not null && rows is not null)
            {
                section.Apply(shown, rows, actions.Decide(shown));
            }
        };
    }

    public static void Badges(IReadOnlyDictionary<string, int> undelivered, IBoardSurface surface)
    {
        ArgumentNullException.ThrowIfNull(undelivered);
        ArgumentNullException.ThrowIfNull(surface);

        foreach ((string cardKey, int count) in undelivered)
        {
            if (count > 0)
            {
                surface.SetFacet(cardKey, CardFacet.Badge(Slot, BadgeOrder, new UndeliveredBadge(count)));
            }
            else
            {
                surface.ClearFacet(cardKey, Slot);
            }
        }
    }
}
