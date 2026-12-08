using Theseus.Core.Cards;
using Theseus.Core.Refresh;

namespace Theseus.App.Features;

internal sealed class BoardSurface(CardFacetBoard facets, CardFacetPresenter presenter, Action<string> notice)
    : IBoardSurface
{
    public void SetFacet(string cardKey, CardFacet facet)
    {
        if (facets.Set(cardKey, facet))
        {
            presenter.Sync(cardKey);
        }
    }

    public void ClearFacet(string cardKey, string slot)
    {
        if (facets.Clear(cardKey, slot))
        {
            presenter.Sync(cardKey);
        }
    }

    public void Notice(string text) => notice(text);
}
