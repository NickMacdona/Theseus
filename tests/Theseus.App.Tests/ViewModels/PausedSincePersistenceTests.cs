using Theseus.App.ViewModels;
using Theseus.Model.Domain;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A pause keeps when it began, so "Leave it paused" holds for that pause and the question comes back only when the card
/// is paused again (1.6b follow-up: it was not offered for a card the owner paused, whose pause had no time).
/// </summary>
[TestFixture]
public class PausedSincePersistenceTests
{
    [Test]
    public void APause_IsStampedWhenSaved_AndKeepsItsTimeAcrossARefreshAndALaterSave()
    {
        BoardFixture fixture = new BoardFixture().With("one");
        fixture.Board.Refresh();

        WorkstreamCardViewModel card = fixture.Card("one")!;
        card.Workstream = card.Workstream.WithHold(CardHold.ByOwner);
        fixture.Board.Persist(card);
        DateTimeOffset? paused = card.Workstream.PausedUtc;

        fixture.Board.Refresh();
        card = fixture.Card("one")!;
        card.Workstream = card.Workstream with { EveryStartPrompt = "Something." };
        fixture.Board.Persist(card);
        fixture.Board.Refresh();

        Assert.That(paused, Is.Not.Null);
        Assert.That(fixture.Card("one")!.Workstream.PausedUtc, Is.EqualTo(paused));
    }

    [Test]
    public void AnUnpause_ClearsIt_SoTheNextPauseIsANewOne()
    {
        BoardFixture fixture = new BoardFixture().With("one");
        fixture.Board.Refresh();

        WorkstreamCardViewModel card = fixture.Card("one")!;
        card.Workstream = card.Workstream.WithHold(new CardHold(null, null, DateTimeOffset.UnixEpoch));
        fixture.Board.Persist(card);
        card.Workstream = card.Workstream.Resume();
        fixture.Board.Persist(card);
        fixture.Board.Refresh();

        Assert.That(fixture.Card("one")!.Workstream.PausedUtc, Is.Null);
    }
}
