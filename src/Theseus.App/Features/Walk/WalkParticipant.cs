using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Refresh;
using Theseus.Core.Walk;

namespace Theseus.App.Features.Walk;

/// <summary>
/// Follows each card's lane off the UI thread, so a move into or out of a pack stage claims or gives
/// back the stage's locks, and shows on the cards and in the drawer what the locks feature does not:
/// stage locks the card neither holds nor waits for, and the current pass's case counts.
/// </summary>
/// <param name="lanes">The board's lanes as configured now.</param>
internal sealed class WalkParticipant(WalkService service, WalkDrawerSectionViewModel drawer, Func<IReadOnlyList<string>> lanes) : IRefreshParticipant
{
    public const string LocksSlot = "walk.stage-locks";

    public const string CasesSlot = "walk.cases";

    public const int BadgeOrder = 70;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    public string Name => "stage locks and cases";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<WalkView> views = await service.ObserveAsync(snapshot.Cards, BoardLanes.Sanitise(lanes()), cancellationToken)
            .ConfigureAwait(false);
        string? drawerCard = drawer.CardKey;
        WalkView? drawerView = drawerCard is null ? null : await service.ViewAsync(drawerCard, cancellationToken).ConfigureAwait(false);

        Dictionary<string, WalkView> inStage = new(StringComparer.OrdinalIgnoreCase);

        foreach (WalkView view in views)
        {
            inStage[view.CardKey] = view;
        }

        return surface =>
        {
            foreach (Workstream card in snapshot.Cards)
            {
                WalkView? view = inStage.GetValueOrDefault(card.Key);

                if (view is { LocksNotHeld: true })
                {
                    surface.SetFacet(card.Key, CardFacet.Badge(LocksSlot, BadgeOrder, new StageLocksBadge(StageLocksBadge.NotHeld)));
                }
                else
                {
                    surface.ClearFacet(card.Key, LocksSlot);
                }

                if (CaseCountsBadge.For(view?.Current) is { } cases)
                {
                    surface.SetFacet(card.Key, CardFacet.Badge(CasesSlot, BadgeOrder + 1, cases));
                }
                else
                {
                    surface.ClearFacet(card.Key, CasesSlot);
                }
            }

            drawer.Show(drawerCard, drawerView);
        };
    }
}
