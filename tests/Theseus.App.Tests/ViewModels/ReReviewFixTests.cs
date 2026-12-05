using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The re-review of PR 2's fixes: a ticked card that leaves the grid is unticked, and the selected-card commands take only
/// shown cards (item 1).
/// </summary>
[TestFixture]
public class ReReviewFixTests
{
    private static BoardFixture Board()
    {
        BoardFixture fixture = new BoardFixture().With("ad-hoc").With("member");
        fixture.Board.Refresh();

        return fixture;
    }

    [Test]
    public void ATickedCard_WhoseProjectBeginsToRead_IsUnticked()
    {
        BoardFixture fixture = Board();
        WorkstreamCardViewModel member = fixture.Card("member")!;
        member.IsSelected = true;

        fixture.Board.KeepOutOfGrid = card => card.Key == "member";
        fixture.Board.Refresh();

        Assert.That(fixture.Card("member")!.IsSelected, Is.False, "the first catalogue landing took it out of sight");
        Assert.That(fixture.Board.ChosenCards, Is.Empty);
    }

    [Test]
    public void ATickedCard_ThatJoinsAReadableProject_IsUnticked()
    {
        BoardFixture fixture = Board();
        bool named = false;
        fixture.Board.KeepOutOfGrid = card => named && card.Key == "member";
        fixture.Board.Refresh();
        WorkstreamCardViewModel member = fixture.Card("member")!;
        member.IsSelected = true;

        named = true;
        fixture.Board.Refresh();

        Assert.That(fixture.Card("member")!.IsSelected, Is.False, "the refresh after its project file named it took it out of sight");
    }

    [Test]
    public void TheSelectedCardCommands_TakeOnlyShownCards_EvenIfAHiddenOneIsTicked()
    {
        BoardFixture fixture = Board();
        fixture.Board.KeepOutOfGrid = card => card.Key == "member";
        fixture.Board.Refresh();
        fixture.Card("ad-hoc")!.IsSelected = true;

        fixture.Card("member")!.IsSelected = true;

        Assert.That(fixture.Board.ChosenCards.Select(card => card.Key), Is.EqualTo(new[] { "ad-hoc" }));
    }
}
