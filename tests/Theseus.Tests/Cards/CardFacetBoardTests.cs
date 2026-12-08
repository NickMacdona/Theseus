using Theseus.Core.Cards;

namespace Theseus.Tests.Cards;

[TestFixture]
public class CardFacetBoardTests
{
    [Test]
    public void Set_ShowsTheFacetOnItsCardAndKind()
    {
        CardFacetBoard board = new();

        board.Set("card-one", CardFacet.Badge("feature.badge", 1, "badge"));
        board.Set("card-one", CardFacet.Line("feature.line", 1, "line"));

        Assert.That(board.For("card-one", CardFacetKind.Badge).Select(facet => facet.ViewModel), Is.EqualTo(new[] { "badge" }));
        Assert.That(board.For("card-one", CardFacetKind.Line).Select(facet => facet.ViewModel), Is.EqualTo(new[] { "line" }));
        Assert.That(board.For("card-two", CardFacetKind.Badge), Is.Empty);
    }

    [Test]
    public void Set_ReplacesWhatTheSlotHeld()
    {
        CardFacetBoard board = new();
        board.Set("card-one", CardFacet.Badge("feature.badge", 1, "old"));

        bool changed = board.Set("card-one", CardFacet.Badge("feature.badge", 1, "new"));

        Assert.That(changed, Is.True);
        Assert.That(board.For("card-one", CardFacetKind.Badge).Select(facet => facet.ViewModel), Is.EqualTo(new[] { "new" }));
    }

    [Test]
    public void Set_SaysNothingChangedForAnEqualFacet()
    {
        CardFacetBoard board = new();
        board.Set("card-one", CardFacet.Badge("feature.badge", 1, "same"));

        Assert.That(board.Set("card-one", CardFacet.Badge("feature.badge", 1, "same")), Is.False);
    }

    [Test]
    public void Set_MovesASlotBetweenKinds()
    {
        CardFacetBoard board = new();
        board.Set("card-one", CardFacet.Badge("feature.thing", 1, "x"));

        board.Set("card-one", CardFacet.Line("feature.thing", 1, "x"));

        Assert.That(board.For("card-one", CardFacetKind.Badge), Is.Empty);
        Assert.That(board.For("card-one", CardFacetKind.Line), Has.Count.EqualTo(1));
    }

    [Test]
    public void Set_TreatsCardKeysWithoutRegardToCase()
    {
        CardFacetBoard board = new();

        board.Set("Card-One", CardFacet.Badge("feature.badge", 1, "x"));

        Assert.That(board.For("card-one", CardFacetKind.Badge), Has.Count.EqualTo(1));
    }

    [Test]
    public void Set_DefaultsAFacetBuiltWithoutAKindToABadge()
    {
        CardFacetBoard board = new();

        board.Set("card-one", new CardFacet("feature.badge", 1, "x"));

        Assert.That(board.For("card-one", CardFacetKind.Badge), Has.Count.EqualTo(1));
    }

    [Test]
    public void Clear_RemovesOnlyThatSlot()
    {
        CardFacetBoard board = new();
        board.Set("card-one", CardFacet.Badge("a", 1, "a"));
        board.Set("card-one", CardFacet.Badge("b", 2, "b"));

        bool changed = board.Clear("card-one", "a");

        Assert.That(changed, Is.True);
        Assert.That(board.For("card-one", CardFacetKind.Badge).Select(facet => facet.Slot), Is.EqualTo(new[] { "b" }));
    }

    [Test]
    public void Clear_SaysNothingChangedForAnEmptySlot()
    {
        Assert.That(new CardFacetBoard().Clear("card-one", "a"), Is.False);
    }

    [Test]
    public void Remove_ForgetsEverythingOnTheCard()
    {
        CardFacetBoard board = new();
        board.Set("card-one", CardFacet.Badge("a", 1, "a"));
        board.Set("card-two", CardFacet.Badge("a", 1, "a"));

        board.Remove("card-one");

        Assert.That(board.For("card-one", CardFacetKind.Badge), Is.Empty);
        Assert.That(board.For("card-two", CardFacetKind.Badge), Has.Count.EqualTo(1));
    }

    [Test]
    public void For_OrdersByOrderThenSlot()
    {
        CardFacetBoard board = new();
        board.Set("card-one", CardFacet.Badge("z", 5, "last"));
        board.Set("card-one", CardFacet.Badge("b", 1, "second"));
        board.Set("card-one", CardFacet.Badge("a", 1, "first"));
        board.Set("card-one", CardFacet.Badge("m", -3, "zeroth"));

        Assert.That(board.For("card-one", CardFacetKind.Badge).Select(facet => facet.ViewModel),
            Is.EqualTo(new[] { "zeroth", "first", "second", "last" }));
    }

    [Test]
    public void Set_RefusesAnEmptyCardKeyOrSlot()
    {
        CardFacetBoard board = new();

        Assert.Throws<ArgumentException>(() => board.Set(" ", CardFacet.Badge("a", 1, "a")));
        Assert.Throws<ArgumentException>(() => board.Set("card-one", CardFacet.Badge("", 1, "a")));
    }
}
