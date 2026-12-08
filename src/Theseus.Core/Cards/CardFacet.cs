namespace Theseus.Core.Cards;

/// <summary>
/// Something a feature shows on a card. The slot names it: setting the same slot on the same card
/// replaces it. The view model is drawn through a data template looked up by its type.
/// </summary>
/// <param name="Slot">Unique per card. Prefix it with the feature's name.</param>
/// <param name="Order">Position among the card's facets of the same kind, lowest first.</param>
/// <param name="ViewModel">
/// Keep it equal (by <see cref="object.Equals(object)"/>) from one refresh to the next when nothing
/// changed, so the card is left untouched.
/// </param>
public sealed record CardFacet(string Slot, int Order, object ViewModel)
{
    public CardFacetKind Kind { get; init; } = CardFacetKind.Badge;

    public static CardFacet Badge(string slot, int order, object viewModel) =>
        new(slot, order, viewModel) { Kind = CardFacetKind.Badge };

    public static CardFacet Line(string slot, int order, object viewModel) =>
        new(slot, order, viewModel) { Kind = CardFacetKind.Line };
}
