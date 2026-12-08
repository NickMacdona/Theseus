namespace Theseus.Core.Cards;

/// <summary>
/// Every facet on the board, held by card key. A card's view model can be rebuilt or replaced by a
/// refresh; what features put on the card is kept here and shown again on whatever stands for that key.
/// </summary>
public sealed class CardFacetBoard
{
    private readonly Dictionary<string, Dictionary<string, CardFacet>> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <returns>False when the card already showed exactly this facet.</returns>
    public bool Set(string cardKey, CardFacet facet)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);
        ArgumentNullException.ThrowIfNull(facet);
        ArgumentException.ThrowIfNullOrWhiteSpace(facet.Slot, nameof(facet));

        lock (_gate)
        {
            if (!_cards.TryGetValue(cardKey, out Dictionary<string, CardFacet>? slots))
            {
                slots = new Dictionary<string, CardFacet>(StringComparer.Ordinal);
                _cards[cardKey] = slots;
            }

            if (slots.TryGetValue(facet.Slot, out CardFacet? current) && current.Equals(facet))
            {
                return false;
            }

            slots[facet.Slot] = facet;

            return true;
        }
    }

    /// <returns>False when the card had nothing in that slot.</returns>
    public bool Clear(string cardKey, string slot)
    {
        lock (_gate)
        {
            if (!_cards.TryGetValue(cardKey, out Dictionary<string, CardFacet>? slots) || !slots.Remove(slot))
            {
                return false;
            }

            if (slots.Count == 0)
            {
                _cards.Remove(cardKey);
            }

            return true;
        }
    }

    /// <summary>Forgets everything shown on one card, for when the card itself is deleted.</summary>
    public bool Remove(string cardKey)
    {
        lock (_gate)
        {
            return _cards.Remove(cardKey);
        }
    }

    /// <summary>The card's facets of one kind, by order and then by slot so equal orders stay put.</summary>
    public IReadOnlyList<CardFacet> For(string cardKey, CardFacetKind kind)
    {
        lock (_gate)
        {
            return _cards.TryGetValue(cardKey, out Dictionary<string, CardFacet>? slots)
                ?
                [
                    .. slots.Values
                        .Where(facet => facet.Kind == kind)
                        .OrderBy(facet => facet.Order)
                        .ThenBy(facet => facet.Slot, StringComparer.Ordinal),
                ]
                : [];
        }
    }
}
