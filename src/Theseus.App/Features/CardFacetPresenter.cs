using Theseus.App.ViewModels;
using Theseus.Core.Cards;

namespace Theseus.App.Features;

/// <summary>
/// Puts the facet board's content onto whatever card view models stand for each key right now.
/// Runs after every board refresh, so a card that was replaced shows what the old one did.
/// </summary>
internal sealed class CardFacetPresenter
{
    private readonly BoardViewModel _board;
    private readonly CardFacetBoard _facets;

    public CardFacetPresenter(BoardViewModel board, CardFacetBoard facets)
    {
        _board = board;
        _facets = facets;

        board.Refreshed += (_, _) => SyncAll();
        board.CardRemoved += (_, key) => facets.Remove(key);
    }

    public void SyncAll()
    {
        foreach (WorkstreamCardViewModel card in _board.Cards)
        {
            Show(card);
        }
    }

    public void Sync(string cardKey)
    {
        if (_board.Card(cardKey) is { } card)
        {
            Show(card);
        }
    }

    private void Show(WorkstreamCardViewModel card)
    {
        InPlace.Update(card.Badges, [.. _facets.For(card.Key, CardFacetKind.Badge).Select(facet => facet.ViewModel)]);
        InPlace.Update(card.Lines, [.. _facets.For(card.Key, CardFacetKind.Line).Select(facet => facet.ViewModel)]);
    }
}
