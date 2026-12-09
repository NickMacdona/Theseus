using Theseus.Core.Notes;
using static Theseus.Tests.Notes.NoteFixtures;

namespace Theseus.Tests.Notes;

[TestFixture]
public class CardResolutionTests
{
    private static readonly NoteCard[] Cards =
    [
        Card("api-gateway", "Gateway"),
        Card("ui-forms", "Contact forms"),
        Card("ui-forms-2", "Contact Forms"),
        Card("gateway", "Something else"),
    ];

    [Test]
    public void Resolve_FindsACardByItsExactKey()
    {
        Assert.That(CardResolution.Resolve(Cards, "ui-forms").Card?.Key, Is.EqualTo("ui-forms"));
    }

    [Test]
    public void Resolve_PrefersAKeyOverATitleThatReadsTheSame()
    {
        Assert.That(CardResolution.Resolve(Cards, "gateway").Card?.Key, Is.EqualTo("gateway"));
    }

    [Test]
    public void Resolve_FindsACardByAUniqueTitleIgnoringCase()
    {
        Assert.That(CardResolution.Resolve(Cards, "SOMETHING else").Card?.Key, Is.EqualTo("gateway"));
    }

    [Test]
    public void Resolve_RefusesATitleThatMoreThanOneCardHasAndListsThem()
    {
        CardResolution resolution = CardResolution.Resolve(Cards, "contact forms");

        Assert.Multiple(() =>
        {
            Assert.That(resolution.Card, Is.Null);
            Assert.That(resolution.Error, Does.Contain("2 cards").And.Contain("ui-forms").And.Contain("ui-forms-2"));
        });
    }

    [Test]
    public void Resolve_RefusesANameNoCardHasAndListsTheCards()
    {
        CardResolution resolution = CardResolution.Resolve(Cards, "nowhere");

        Assert.Multiple(() =>
        {
            Assert.That(resolution.Card, Is.Null);
            Assert.That(resolution.Error, Does.Contain("nowhere").And.Contain("api-gateway").And.Contain("ui-forms-2"));
        });
    }

    [Test]
    public void Resolve_LeavesArchivedCardsOutOfTheCandidates()
    {
        CardResolution resolution = CardResolution.Resolve([Card("live-card", "Live"), Card("old-card", "Old", archived: true)], "nowhere");

        Assert.That(resolution.Error, Does.Contain("live-card").And.Not.Contain("old-card"));
    }

    [Test]
    public void Resolve_RefusesAnEmptyName()
    {
        Assert.That(CardResolution.Resolve(Cards, " ").Error, Does.Contain("No card was named"));
    }

    [Test]
    public void Refusal_StopsACardSendingANoteToItself()
    {
        NoteCard card = Card("ui-forms", "Contact forms");

        Assert.That(NoteMessages.Refusal(card, card, "hello"), Does.Contain("itself"));
    }

    [Test]
    public void Refusal_StopsAnEmptyOrOverlongNote()
    {
        NoteCard to = Card("ui-forms", "Contact forms");

        Assert.Multiple(() =>
        {
            Assert.That(NoteMessages.Refusal(null, to, "  "), Does.Contain("needs some text"));
            Assert.That(NoteMessages.Refusal(null, to, new string('x', NoteMessages.MaxLength + 1)), Does.Contain("limited"));
            Assert.That(NoteMessages.Refusal(null, to, "fine"), Is.Null);
        });
    }
}
