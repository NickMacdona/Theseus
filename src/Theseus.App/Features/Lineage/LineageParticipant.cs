using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Lineage;

/// <summary>
/// The feature's share of a refresh: reloads lineage from the cards' files, tells forks of any parent
/// checkpoint they have not heard of, and shows the badges, the tree and the drawer section.
/// </summary>
internal sealed class LineageParticipant(
    LineageStore store,
    LineageBook book,
    LineageService service,
    LineagePanelViewModel panel,
    LineageSectionViewModel drawer) : IRefreshParticipant
{
    public const string ForkOfSlot = "lineage.fork-of";

    public const string ForksSlot = "lineage.forks";

    public const int BadgeOrder = 60;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    public string Name => "lineage";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        book.SetCards(snapshot.Cards);

        IReadOnlyDictionary<string, CardLineage> lineages = await store.ReadAllAsync(cancellationToken).ConfigureAwait(false);

        book.PutAll(lineages);
        await KeepTitlesAsync(snapshot.Cards, lineages, cancellationToken).ConfigureAwait(false);
        await service.TellForksOfNewCheckpointsAsync(cancellationToken).ConfigureAwait(false);

        long? window = service.Settings.ContextWindowTokens;
        IReadOnlyDictionary<string, CardLineage> known = book.Lineages;
        IReadOnlyList<LineageNode> nodes = LineageTree.Build(snapshot.Cards, known, snapshot.Sessions, book.Gauge, window);
        Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards)
        {
            titles.TryAdd(card.Key, card.Title);
        }

        Dictionary<string, (LineageBadge? ForkOf, LineageBadge? Forks)> badges = new(StringComparer.OrdinalIgnoreCase);

        foreach (string key in titles.Keys)
        {
            CardLineage lineage = known.TryGetValue(key, out CardLineage? found) ? found : CardLineage.None;

            badges[key] = (
                lineage.Origin is { } origin
                    ? LineageBadge.ForkOf(origin, titles.TryGetValue(origin.ParentKey, out string? parent) ? parent : origin.ParentTitle)
                    : null,
                lineage.Children.Count > 0 ? LineageBadge.Forks(lineage.Children.Count) : null);
        }

        string? drawerCard = drawer.CardKey;
        LineageDrawerData drawerData = drawerCard is null
            ? LineageDrawerData.Empty
            : LineageDrawerData.From(drawerCard, book, snapshot.Sessions, window);

        return surface =>
        {
            panel.Show(nodes);

            foreach (KeyValuePair<string, (LineageBadge? ForkOf, LineageBadge? Forks)> entry in badges)
            {
                Set(surface, entry.Key, ForkOfSlot, BadgeOrder, entry.Value.ForkOf);
                Set(surface, entry.Key, ForksSlot, BadgeOrder + 1, entry.Value.Forks);
            }

            drawer.Show(drawerCard, drawerData);
        };
    }

    private static void Set(IBoardSurface surface, string cardKey, string slot, int order, LineageBadge? badge)
    {
        if (badge is null)
        {
            surface.ClearFacet(cardKey, slot);
        }
        else
        {
            surface.SetFacet(cardKey, CardFacet.Badge(slot, order, badge));
        }
    }

    /// <summary>A card that leaves the board is named in the tree by the title its file last held.</summary>
    private async Task KeepTitlesAsync(IReadOnlyList<Workstream> cards, IReadOnlyDictionary<string, CardLineage> lineages, CancellationToken cancellationToken)
    {
        foreach (Workstream card in cards)
        {
            if (lineages.TryGetValue(card.Key, out CardLineage? lineage)
                && (lineage.Origin is not null || lineage.Children.Count > 0)
                && lineage.Title != card.Title)
            {
                book.Put(card.Key, await store.UpdateAsync(card.Key, current => current with { Title = card.Title }, cancellationToken)
                    .ConfigureAwait(false));
            }
        }
    }
}
