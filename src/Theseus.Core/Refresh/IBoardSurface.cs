using Theseus.Core.Cards;

namespace Theseus.Core.Refresh;

/// <summary>What a refresh participant may change on the board. Only ever called on the UI thread.</summary>
public interface IBoardSurface
{
    void SetFacet(string cardKey, CardFacet facet);

    void ClearFacet(string cardKey, string slot);

    /// <summary>Shows one line in the window's notice strip.</summary>
    void Notice(string text);
}
