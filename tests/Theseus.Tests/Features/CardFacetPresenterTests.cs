using System.Collections.Specialized;
using Theseus.App.Features;
using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Features;

[TestFixture]
public class CardFacetPresenterTests
{
    private BoardFixture _fixture = null!;
    private CardFacetBoard _facets = null!;
    private CardFacetPresenter _presenter = null!;
    private BoardSurface _surface = null!;
    private List<string> _notices = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new BoardFixture().With("card-one").With("card-two");
        _facets = new CardFacetBoard();
        _presenter = new CardFacetPresenter(_fixture.Board, _facets);
        _notices = [];
        _surface = new BoardSurface(_facets, _presenter, _notices.Add);
        _fixture.Board.Refresh();
    }

    [Test]
    public void SetFacet_ShowsABadgeOnTheCardWithThatKey()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("sample.badge", 1, "badge"));

        Assert.That(_fixture.Card("card-one")!.Badges, Is.EqualTo(new object[] { "badge" }));
        Assert.That(_fixture.Card("card-one")!.Lines, Is.Empty);
        Assert.That(_fixture.Card("card-two")!.Badges, Is.Empty);
    }

    [Test]
    public void SetFacet_ShowsALineOnTheCardWithThatKey()
    {
        _surface.SetFacet("card-one", CardFacet.Line("sample.line", 1, "line"));

        Assert.That(_fixture.Card("card-one")!.Lines, Is.EqualTo(new object[] { "line" }));
        Assert.That(_fixture.Card("card-one")!.Badges, Is.Empty);
    }

    [Test]
    public void SetFacet_ReplacesTheSlotInPlace()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "first"));
        _surface.SetFacet("card-one", CardFacet.Badge("b", 2, "second"));

        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "changed"));

        Assert.That(_fixture.Card("card-one")!.Badges, Is.EqualTo(new object[] { "changed", "second" }));
    }

    [Test]
    public void SetFacet_OrdersBadgesByOrder()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("late", 9, "late"));
        _surface.SetFacet("card-one", CardFacet.Badge("early", 1, "early"));
        _surface.SetFacet("card-one", CardFacet.Badge("middle", 5, "middle"));

        Assert.That(_fixture.Card("card-one")!.Badges, Is.EqualTo(new object[] { "early", "middle", "late" }));
    }

    [Test]
    public void SetFacet_RaisesNoChangeWhenTheFacetIsEqualToTheOneShown()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, new Chip("same")));
        CountChanges(_fixture.Card("card-one")!);

        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, new Chip("same")));
        _fixture.Board.Refresh();

        Assert.That(Changes, Is.Zero);
    }

    [Test]
    public void SetFacet_TouchesOnlyTheSlotThatChanged()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "a"));
        _surface.SetFacet("card-one", CardFacet.Badge("b", 2, "b"));
        _surface.SetFacet("card-one", CardFacet.Badge("c", 3, "c"));
        CountChanges(_fixture.Card("card-one")!);

        _surface.SetFacet("card-one", CardFacet.Badge("d", 4, "d"));

        Assert.That(Changes, Is.EqualTo(1), "one insert, and the three already shown are left alone");
    }

    [Test]
    public void SetFacet_ForACardNotOnTheBoardIsKeptForWhenItArrives()
    {
        _surface.SetFacet("card-three", CardFacet.Badge("a", 1, "waiting"));

        _fixture.With("card-three");
        _fixture.Board.Refresh();

        Assert.That(_fixture.Card("card-three")!.Badges, Is.EqualTo(new object[] { "waiting" }));
    }

    [Test]
    public void ClearFacet_TakesTheBadgeOffTheCard()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "a"));
        _surface.SetFacet("card-one", CardFacet.Badge("b", 2, "b"));

        _surface.ClearFacet("card-one", "a");

        Assert.That(_fixture.Card("card-one")!.Badges, Is.EqualTo(new object[] { "b" }));
    }

    [Test]
    public void Refresh_KeepsFacetsOnACardKeptInPlace()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "a"));
        WorkstreamCardViewModel before = _fixture.Card("card-one")!;

        _fixture.Board.Refresh();

        Assert.That(_fixture.Card("card-one"), Is.SameAs(before));
        Assert.That(before.Badges, Is.EqualTo(new object[] { "a" }));
    }

    [Test]
    public void Refresh_PutsFacetsBackOnACardWhoseViewModelWasReplaced()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "badge"));
        _surface.SetFacet("card-one", CardFacet.Line("b", 1, "line"));
        WorkstreamCardViewModel before = _fixture.Card("card-one")!;

        _fixture.Board.ShowArchived = true;
        _fixture.Board.ShowArchived = false;

        WorkstreamCardViewModel after = _fixture.Card("card-one")!;

        Assert.That(after, Is.Not.SameAs(before), "switching the archive view rebuilds the cards");
        Assert.That(after.Badges, Is.EqualTo(new object[] { "badge" }));
        Assert.That(after.Lines, Is.EqualTo(new object[] { "line" }));
    }

    [Test]
    public void Remove_ForgetsTheDeletedCardsFacets()
    {
        _surface.SetFacet("card-one", CardFacet.Badge("a", 1, "a"));

        _fixture.Board.Remove(_fixture.Card("card-one")!);

        Assert.That(_facets.For("card-one", CardFacetKind.Badge), Is.Empty);
    }

    [Test]
    public void Notice_GoesToTheWindowsNoticeStrip()
    {
        _surface.Notice("something to read");

        Assert.That(_notices, Is.EqualTo(new[] { "something to read" }));
    }

    [Test]
    public void Update_ReordersWithoutRemovingWhatStays()
    {
        System.Collections.ObjectModel.ObservableCollection<object> shown = ["a", "b", "c"];
        List<NotifyCollectionChangedAction> actions = [];
        shown.CollectionChanged += (_, change) => actions.Add(change.Action);

        InPlace.Update(shown, ["c", "a", "b"]);

        Assert.That(shown, Is.EqualTo(new object[] { "c", "a", "b" }));
        Assert.That(actions, Is.All.EqualTo(NotifyCollectionChangedAction.Move));
    }

    [Test]
    public void Update_KeepsTheInstanceOnScreenWhenAnEqualOneArrives()
    {
        Chip shownChip = new("same");
        System.Collections.ObjectModel.ObservableCollection<object> shown = [shownChip];

        InPlace.Update(shown, [new Chip("same")]);

        Assert.That(shown[0], Is.SameAs(shownChip));
    }

    private int Changes { get; set; }

    private void CountChanges(WorkstreamCardViewModel card)
    {
        Changes = 0;
        card.Badges.CollectionChanged += (_, _) => Changes++;
        card.Lines.CollectionChanged += (_, _) => Changes++;
    }

    private sealed record Chip(string Text);
}
