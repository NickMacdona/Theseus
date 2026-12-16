using Theseus.Core.Inbox;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class OwnerNoticeTextTests
{
    private static readonly DateTimeOffset Created = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void For_AQuestionNamesTheCardAndGivesTheQuestion() =>
        Assert.That(OwnerNoticeText.For(Item(InboxItemKind.Question, "Which port should the stack use?")),
            Is.EqualTo(new OwnerNotice("Question from Card one", "Which port should the stack use?")));

    [Test]
    public void For_AStepNamesTheCardAndGivesTheStep() =>
        Assert.That(OwnerNoticeText.For(Item(InboxItemKind.Step, "Sign in to the portal")),
            Is.EqualTo(new OwnerNotice("Step for you from Card one", "Sign in to the portal")));

    [Test]
    public void For_AProposalNamesTheCardAndTheProposedCard() =>
        Assert.That(OwnerNoticeText.For(WaitingItem.ForProposal("card-one", "P1", Created, "Card one", "Split the importer")),
            Is.EqualTo(new OwnerNotice("Proposal from Card one", "Proposes a card: Split the importer")));

    [Test]
    public void For_JoinsTheLinesOfTheTextWithSingleSpaces() =>
        Assert.That(OwnerNoticeText.For(Item(InboxItemKind.Question, "Which port?\n\n  The second   line.")).Body,
            Is.EqualTo("Which port? The second line."));

    [Test]
    public void For_CutsALongBodyToTheLimitAndSaysItWasCut()
    {
        string body = OwnerNoticeText.For(Item(InboxItemKind.Question, string.Join(' ', Enumerable.Repeat("word", 100)))).Body;

        Assert.Multiple(() =>
        {
            Assert.That(body, Has.Length.LessThanOrEqualTo(OwnerNoticeText.MaxBodyLength));
            Assert.That(body, Does.StartWith("word word").And.EndWith("..."));
        });
    }

    [Test]
    public void For_CutsATitleNamingALongCardToTheBalloonLimit()
    {
        WaitingItem item = WaitingItem.From(
            new InboxItem("q1", "card-one", "session-1", InboxItemKind.Question, "Which port?", [], Created,
                InboxItemState.Open, 1, Created, null, null, null),
            new string('x', 100));

        Assert.That(OwnerNoticeText.For(item).Title, Has.Length.EqualTo(OwnerNoticeText.MaxTitleLength).And.EndWith("..."));
    }

    [Test]
    public void Summary_GivesHowManyAreWaiting() =>
        Assert.That(OwnerNoticeText.Summary(5), Is.EqualTo(new OwnerNotice("Theseus inbox", "5 items are waiting on you.")));

    [TestCase(0, null)]
    [TestCase(1, "1")]
    [TestCase(9, "9")]
    [TestCase(12, "9+")]
    public void Overlay_ShowsTheCountUpToNineAndNinePlusAbove(int count, string? expected) =>
        Assert.That(OwnerNoticeText.Overlay(count), Is.EqualTo(expected));

    [TestCase(0, "")]
    [TestCase(2, "2 waiting on you")]
    public void Waiting_SaysHowManyAndIsEmptyAtZero(int count, string expected) =>
        Assert.That(OwnerNoticeText.Waiting(count), Is.EqualTo(expected));

    [TestCase(0, "Theseus - nothing is waiting on you")]
    [TestCase(3, "Theseus - 3 waiting on you")]
    public void TrayTip_NamesTheApplicationAndTheCount(int count, string expected) =>
        Assert.That(OwnerNoticeText.TrayTip(count), Is.EqualTo(expected));

    [Test]
    public void Key_DiffersForTwoItemsWithTheSameIdRaisedAtDifferentTimes()
    {
        WaitingItem first = WaitingItem.ForProposal("card-one", "P1", Created, "Card one", "Split");
        WaitingItem second = WaitingItem.ForProposal("card-one", "P1", Created.AddMinutes(1), "Card one", "Split");

        Assert.That(second.Key, Is.Not.EqualTo(first.Key));
    }

    private static WaitingItem Item(InboxItemKind kind, string text) =>
        WaitingItem.From(new InboxItem("q1", "card-one", "session-1", kind, text, [], Created, InboxItemState.Open, 1,
            Created, null, null, null), "Card one");
}
