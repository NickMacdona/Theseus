using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Tests.Events;
using static Theseus.Tests.Links.LinkFixture;

namespace Theseus.Tests.Links;

[TestFixture]
public class LinkBookTests
{
    private const string MergedText =
        "Blocker cleared: pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4. This card has no open blockers.";

    private LinkFixture _fixture = null!;

    private LinkBook Book => _fixture.Book;

    [SetUp]
    public void SetUp() => _fixture = new LinkFixture();

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task PullRequestLink_ClearsWhenTheFeedReportsItsPullRequestMergedAndTellsTheBlockedCard()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        await _fixture.Feed.PlayAsync(Merged());

        BlockLink cleared = await _fixture.LinkOfAsync(link.Id);
        SessionMessage message = _fixture.Mailbox.Pending(W).Single();

        Assert.Multiple(() =>
        {
            Assert.That(link.State, Is.EqualTo(LinkState.Open));
            Assert.That(cleared.State, Is.EqualTo(LinkState.Cleared));
            Assert.That(cleared.Closure!.By, Is.EqualTo(LinkCloser.Merge));
            Assert.That(cleared.Closure.PullRequest, Is.EqualTo(Pr.Url));
            Assert.That(cleared.ClearedMessageId, Is.EqualTo(message.Id));
            Assert.That((message.Kind, message.Urgency, message.SessionId, message.Text),
                Is.EqualTo((LinkBook.ClearedKind, MessageUrgency.Interrupt, (string?)null, MergedText)));
        });
    }

    [Test]
    public async Task PullRequestLink_HasTheBlockedCardWatchThePullRequestAndStopsWhenItsMergeClearsTheLink()
    {
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;
        IReadOnlyList<string>? whileOpen = _fixture.Watches.Find(W)?.PullRequests;

        await _fixture.Feed.PlayAsync(Pr.State(), Merged());

        Assert.Multiple(() =>
        {
            Assert.That(link.WatchAdded, Is.True);
            Assert.That(whileOpen, Is.EqualTo(new[] { Pr.Url }));
            Assert.That(_fixture.Watches.Find(W), Is.Null);
            Assert.That(_fixture.WatchStore.Watched(W), Is.Empty);
        });
    }

    [Test]
    public async Task PullRequestLink_LeavesAWatchTheCardAlreadyHadWhenTheLinkCloses()
    {
        await _fixture.WatchList.WatchAsync(W, Pr.Url, CancellationToken.None);
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        await Book.WithdrawAsync(link.Id, LinkActor.Owner, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(link.WatchAdded, Is.False);
            Assert.That(_fixture.Watches.Find(W)!.PullRequests, Is.EqualTo(new[] { Pr.Url }));
        });
    }

    [Test]
    public async Task PullRequestLink_WatchGoesWhenTheLinkIsWithdrawnOrClearedByTheOwner()
    {
        BlockLink withdrawn = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;
        BlockLink cleared = (await _fixture.LinkAsync(C, LinkBlocker.PullRequest(Url124), session: null)).Link!;

        await Book.WithdrawAsync(withdrawn.Id, LinkActor.Owner, CancellationToken.None);
        await Book.ClearAsync(cleared.Id, LinkActor.Owner, CancellationToken.None);

        Assert.That(_fixture.Watches.Cards, Is.Empty);
    }

    [Test]
    public async Task PullRequestLink_WatchIsStillRemovedByANewBookOverTheSameData()
    {
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        await _fixture.NewBook().WithdrawAsync(link.Id, LinkActor.Owner, CancellationToken.None);

        Assert.That(_fixture.WatchStore.Watched(W), Is.Empty);
    }

    [Test]
    public async Task Link_ToAPullRequestAlreadyMergedAddsNoWatch()
    {
        await _fixture.Feed.PlayAsync(Merged());

        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        Assert.That((link.State, link.WatchAdded, _fixture.Watches.Find(W)), Is.EqualTo((LinkState.Cleared, false, (CardWatch?)null)));
    }

    [Test]
    public async Task PullRequestLink_StaysOpenWhileItsPullRequestIsActiveAndOnOtherFacts()
    {
        await _fixture.Feed.PlayAsync(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Pending)));
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        await _fixture.Feed.PlayAsync(
            Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Failed)),
            Pr.State(minute: 2, target: Pr.MovedTarget, checks: Pr.Build("b1", PullRequestCheckState.Failed)));
        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Open));
        Assert.That(_fixture.Mailbox.Pending(W), Is.Empty);
    }

    [Test]
    public async Task CardLink_ClearsOnlyWhenTheSecondOfTheBlockingCardsTwoPullRequestsMerges()
    {
        _fixture.Watch(B, Pr.Url, Url124);
        await _fixture.Feed.PlayAsync(Pr.State(), Second());
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        await _fixture.Feed.PlayAsync(Merged());
        LinkState afterFirst = (await _fixture.LinkOfAsync(link.Id)).State;
        int messagesAfterFirst = _fixture.Mailbox.Pending(W).Count;

        await _fixture.Feed.PlayAsync(Second(PullRequestStatus.Merged, minute: 2));

        Assert.Multiple(() =>
        {
            Assert.That(afterFirst, Is.EqualTo(LinkState.Open));
            Assert.That(messagesAfterFirst, Is.Zero);
            Assert.That(_fixture.Mailbox.Pending(W).Single().Text, Is.EqualTo(
                "Blocker cleared: every pull request watched by card \"Blocking work\" (card-b) has merged (the last was pull request 124 "
                + "\"Add the other thing\" in repo sample-repo, merged into main as 9f8e7d6). This card has no open blockers."));
        });
        Assert.That((await _fixture.LinkOfAsync(link.Id)).Closure!.PullRequest, Is.EqualTo(Url124));
    }

    [Test]
    public async Task CardLink_ClearsWhenTheBlockingCardStopsWatchingItsOnlyUnmergedPullRequest()
    {
        _fixture.Watch(B, Pr.Url, Url124);
        await _fixture.Feed.PlayAsync(Pr.State(), Second());
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;
        await _fixture.Feed.PlayAsync(Merged());

        _fixture.Watch(B, Pr.Url);
        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Cleared));
        Assert.That(_fixture.Mailbox.Pending(W).Single().Text, Does.StartWith("Blocker cleared: every pull request watched by card \"Blocking work\""));
    }

    [Test]
    public async Task CardLink_StaysOpenWhenTheBlockingCardStartsWatchingAnotherPullRequestBeforeTheFirstMerges()
    {
        _fixture.Watch(B, Pr.Url);
        await _fixture.Feed.PlayAsync(Pr.State(), Second());
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        _fixture.Watch(B, Pr.Url, Url124);
        await _fixture.Feed.PlayAsync(Merged());
        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Open));
    }

    [Test]
    public async Task CardLink_ToACardThatWatchesNothingNeverClearsByItself()
    {
        await _fixture.Feed.PlayAsync(Pr.State(), Merged());
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Open));
    }

    [Test]
    public async Task CardLink_WhoseBlockingCardWatchesAPullRequestNotSeenYetStaysOpen()
    {
        _fixture.Watch(B, Pr.Url, Url124);
        await _fixture.Feed.PlayAsync(Pr.State());
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        await _fixture.Feed.PlayAsync(Merged());
        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Open));
    }

    [Test]
    public async Task Abandoned_TellsTheBlockedCardOnceAsAFactAndLeavesTheLinkOpen()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        await _fixture.Feed.PlayAsync(Pr.State(PullRequestStatus.Abandoned, minute: 1));
        await _fixture.Feed.HandAsync(_fixture.Feed.Facts[^1]);
        await Book.EvaluateAsync(CancellationToken.None);

        LinkSnapshot snapshot = await Book.SnapshotAsync(CancellationToken.None);
        SessionMessage message = _fixture.Mailbox.Pending(W).Single();

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.OpenOn(W).Single().Link.Id, Is.EqualTo(link.Id));
            Assert.That(snapshot.OpenOn(W).Single().BlockerAbandoned, Is.True);
            Assert.That((message.Kind, message.Urgency), Is.EqualTo((LinkBook.AbandonedKind, MessageUrgency.Normal)));
            Assert.That(message.Text, Is.EqualTo("Blocking pull request 123 \"Add the thing\" in repo sample-repo was abandoned. The block stays in place."));
        });
    }

    [Test]
    public async Task Abandoned_PullRequestOfABlockingCardIsToldNamingTheCard()
    {
        _fixture.Watch(B, Pr.Url, Url124);
        await _fixture.Feed.PlayAsync(Pr.State(), Second());
        await _fixture.LinkAsync(W, CardBlocker(B));

        await _fixture.Feed.PlayAsync(Second(PullRequestStatus.Abandoned, minute: 1));

        Assert.That(_fixture.Mailbox.Pending(W).Single().Text, Is.EqualTo(
            "Pull request 124 \"Add the other thing\" in repo sample-repo, watched by blocking card \"Blocking work\" (card-b), was abandoned. The block stays in place."));
    }

    [Test]
    public async Task Link_ToAPullRequestAlreadyMergedIsRecordedClearedAtOnceAndSendsNothing()
    {
        await _fixture.Feed.PlayAsync(Pr.State(), Merged());

        LinkOutcome outcome = await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Link!.State, Is.EqualTo(LinkState.Cleared));
            Assert.That(outcome.Link.Closure!.Text, Is.EqualTo(
                "already merged when the link was made: pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4"));
            Assert.That(_fixture.Mailbox.Pending(W), Is.Empty, "the result tells the session; the mailbox does not repeat it");
        });
    }

    [Test]
    public async Task Link_ToACardWhosePullRequestsHaveAllMergedIsRecordedClearedAtOnce()
    {
        _fixture.Watch(B, Pr.Url);
        await _fixture.Feed.PlayAsync(Pr.State(), Merged());

        LinkOutcome outcome = await _fixture.LinkAsync(W, CardBlocker(B));

        Assert.That(outcome.Link!.State, Is.EqualTo(LinkState.Cleared));
    }

    [Test]
    public async Task Link_ToTheCardItselfIsRefused()
    {
        LinkOutcome outcome = await _fixture.LinkAsync(W, CardBlocker(W));

        Assert.That(outcome.Link, Is.Null);
        Assert.That(outcome.Refusal, Is.EqualTo("A card cannot block on itself: card \"Waiting work\" (card-w) was named as its own blocker."));
    }

    [Test]
    public async Task Link_ThatWouldCloseACycleOfTwoIsRefusedNamingTheCycle()
    {
        await _fixture.LinkAsync(B, CardBlocker(W));

        LinkOutcome outcome = await _fixture.LinkAsync(W, CardBlocker(B));

        Assert.That(outcome.Link, Is.Null);
        Assert.That(outcome.Refusal, Is.EqualTo(
            "Refused: this link would make a cycle of blocked cards: card-w is blocked by card-b, card-b is blocked by card-w."));
    }

    [Test]
    public async Task Link_ThatWouldCloseACycleOfThreeIsRefusedNamingTheCycle()
    {
        await _fixture.LinkAsync(B, CardBlocker(C));
        await _fixture.LinkAsync(C, CardBlocker(W));

        LinkOutcome outcome = await _fixture.LinkAsync(W, CardBlocker(B));

        Assert.That(outcome.Refusal, Is.EqualTo(
            "Refused: this link would make a cycle of blocked cards: card-w is blocked by card-b, card-b is blocked by card-c, card-c is blocked by card-w."));
    }

    [Test]
    public async Task Link_ToACardBehindAClosedLinkIsNoCycle()
    {
        BlockLink back = (await _fixture.LinkAsync(B, CardBlocker(W))).Link!;
        await Book.WithdrawAsync(back.Id, LinkActor.Owner, CancellationToken.None);

        LinkOutcome outcome = await _fixture.LinkAsync(W, CardBlocker(B));

        Assert.That(outcome.Link!.State, Is.EqualTo(LinkState.Open));
    }

    [Test]
    public async Task Link_ToABlockerTheCardAlreadyWaitsOnReturnsTheOpenLink()
    {
        BlockLink first = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        LinkOutcome again = await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url + "/"));

        Assert.That((again.Link!.Id, again.AlreadyLinked), Is.EqualTo((first.Id, true)));
    }

    [Test]
    public async Task Withdraw_ByASessionOfTheCardOfALinkASessionMadeWithdrawsIt()
    {
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        LinkOutcome outcome = await Book.WithdrawAsync(link.Id, new LinkActor(W, "another-session-of-w"), CancellationToken.None);

        Assert.That(outcome.Link!.State, Is.EqualTo(LinkState.Withdrawn));
        Assert.That(outcome.Link.Closure!.Text, Is.EqualTo("withdrawn by session another-session-of-w of the card"));
        Assert.That(_fixture.Mailbox.Pending(W), Is.Empty);
    }

    [Test]
    public async Task Withdraw_ByASessionOfAnotherCardIsRefused()
    {
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        LinkOutcome outcome = await Book.WithdrawAsync(link.Id, new LinkActor(B, "session-b"), CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo($"Link {link.Id} is on card card-w, not on this session's card card-b."));
        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Open));
    }

    [Test]
    public async Task Withdraw_ByASessionOfALinkTheOwnerMadeIsRefused()
    {
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url), session: null)).Link!;

        LinkOutcome outcome = await Book.WithdrawAsync(link.Id, new LinkActor(W, SessionW), CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo($"Link {link.Id} was made by the owner; only the owner can withdraw it."));
    }

    [Test]
    public async Task Withdraw_ByTheOwnerWithdrawsAnyLink()
    {
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        LinkOutcome outcome = await Book.WithdrawAsync(link.Id, LinkActor.Owner, CancellationToken.None);

        Assert.That(outcome.Link!.State, Is.EqualTo(LinkState.Withdrawn));
        Assert.That(outcome.Link.Closure!.By, Is.EqualTo(LinkCloser.Owner));
    }

    [Test]
    public async Task Withdraw_OfALinkAlreadyClosedIsRefused()
    {
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;
        await Book.WithdrawAsync(link.Id, LinkActor.Owner, CancellationToken.None);

        LinkOutcome again = await Book.WithdrawAsync(link.Id, LinkActor.Owner, CancellationToken.None);

        Assert.That(again.Refusal, Is.EqualTo($"Link {link.Id} is already withdrawn."));
    }

    [Test]
    public async Task Clear_ByTheOwnerClearsTheLinkAndTellsTheBlockedCard()
    {
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        LinkOutcome outcome = await Book.ClearAsync(link.Id, LinkActor.Owner, CancellationToken.None);

        SessionMessage message = _fixture.Mailbox.Pending(W).Single();
        Assert.Multiple(() =>
        {
            Assert.That(outcome.Link!.State, Is.EqualTo(LinkState.Cleared));
            Assert.That(outcome.Link.Closure!.By, Is.EqualTo(LinkCloser.Owner));
            Assert.That((message.Kind, message.Text), Is.EqualTo((LinkBook.ClearedKind,
                "Blocker cleared by the owner: card \"Blocking work\" (card-b). This card has no open blockers.")));
        });
    }

    [Test]
    public async Task Clear_ByASessionIsRefused()
    {
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;

        LinkOutcome outcome = await Book.ClearAsync(link.Id, new LinkActor(W, SessionW), CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo("Only the owner can clear a link by hand."));
    }

    [Test]
    public async Task Merged_HandedAgainSendsTheBlockedCardOneMessage()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Merged());

        await _fixture.Feed.HandAsync(_fixture.Feed.Facts[^1]);
        await _fixture.Feed.HandAsync(_fixture.Feed.Facts[^1]);
        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That(_fixture.Mailbox.Pending(W), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Merged_HandedToANewBookOverTheSameDataSendsNothingMore()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Merged());
        PullRequestFact merged = _fixture.Feed.Facts[^1];

        LinkBook restarted = _fixture.NewBook();
        await _fixture.Feed.HandAsync(merged);
        await restarted.EvaluateAsync(CancellationToken.None);

        Assert.That(_fixture.Mailbox.Pending(W), Has.Count.EqualTo(1));
        Assert.That((await restarted.SnapshotAsync(CancellationToken.None)).OpenOn(W), Is.Empty);
    }

    [Test]
    public async Task Abandoned_HandedToANewBookOverTheSameDataIsNotToldAgain()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Pr.State(PullRequestStatus.Abandoned, minute: 1));

        LinkBook restarted = _fixture.NewBook();
        await _fixture.Feed.HandAsync(_fixture.Feed.Facts[^1]);
        await restarted.EvaluateAsync(CancellationToken.None);

        Assert.That(_fixture.Mailbox.Pending(W), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Evaluate_ClearsALinkWhosePullRequestWasFirstSeenAlreadyMerged()
    {
        BlockLink link = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url))).Link!;

        await _fixture.Feed.PlayAsync(Merged());
        bool factSeen = _fixture.Feed.Facts.Count > 0;
        await Book.EvaluateAsync(CancellationToken.None);

        Assert.That(factSeen, Is.False, "a pull request first seen merged derives no fact");
        Assert.That((await _fixture.LinkOfAsync(link.Id)).State, Is.EqualTo(LinkState.Cleared));
        Assert.That(_fixture.Mailbox.Pending(W).Single().Text, Is.EqualTo(MergedText));
    }

    [Test]
    public async Task Merged_ClearingOneOfTwoBlockersSaysHowManyAreStillOpen()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.LinkAsync(W, CardBlocker(B));

        await _fixture.Feed.PlayAsync(Merged());

        Assert.That(_fixture.Mailbox.Pending(W).Single().Text, Does.EndWith("in repo sample-repo merged into main as 1a2b3c4. This card has 1 other open blocker."));
    }

    [TestCase(0, "This card has no open blockers.")]
    [TestCase(1, "This card has 1 other open blocker.")]
    [TestCase(3, "This card has 3 other open blockers.")]
    public void Remaining_CountsTheOtherOpenBlockers(int stillOpen, string expected) =>
        Assert.That(LinkTexts.Remaining(stillOpen), Is.EqualTo(expected));

    [Test]
    public async Task Logs_RecordLinkedClearedAndWithdrawnOnTheBlockedAndTheBlockingCard()
    {
        BlockLink cleared = (await _fixture.LinkAsync(W, CardBlocker(B), reason: "needs the schema")).Link!;
        await Book.ClearAsync(cleared.Id, LinkActor.Owner, CancellationToken.None);
        BlockLink withdrawn = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;
        await Book.WithdrawAsync(withdrawn.Id, new LinkActor(W, SessionW), CancellationToken.None);

        string[] expected =
        [
            "link.linked: Card \"Waiting work\" (card-w) is blocked by card \"Blocking work\" (card-b). Reason: needs the schema",
            "link.cleared: Card \"Waiting work\" (card-w) is no longer blocked by card \"Blocking work\" (card-b): cleared by the owner.",
            "link.linked: Card \"Waiting work\" (card-w) is blocked by card \"Blocking work\" (card-b).",
            $"link.withdrawn: The link that had card \"Waiting work\" (card-w) blocked by card \"Blocking work\" (card-b) was withdrawn by session {SessionW} of the card.",
        ];
        List<CardLogEntry> onW = await _fixture.LogOfAsync(W);
        List<CardLogEntry> onB = await _fixture.LogOfAsync(B);

        Assert.Multiple(() =>
        {
            Assert.That(onW.Select(entry => $"{entry.Kind}: {entry.Text}"), Is.EqualTo(expected));
            Assert.That(onB.Select(entry => $"{entry.Kind}: {entry.Text}"), Is.EqualTo(expected));
            Assert.That(onW.Select(entry => entry.RelatedCardKey).Distinct(), Is.EqualTo(new[] { B }));
            Assert.That(onB.Select(entry => entry.RelatedCardKey).Distinct(), Is.EqualTo(new[] { W }));
            Assert.That(onW.Select(entry => entry.Reference), Is.EqualTo(new[] { cleared.Id, cleared.Id, withdrawn.Id, withdrawn.Id }));
        });
    }

    [Test]
    public async Task Logs_OfAPullRequestLinkAreKeptOnTheCardsWatchingThePullRequest()
    {
        _fixture.Watch(B, Pr.Url);
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Merged());

        List<CardLogEntry> onB = await _fixture.LogOfAsync(B);

        Assert.That(onB.Select(entry => entry.Kind), Is.EqualTo(new[] { LinkBook.LogLinked, LinkBook.LogCleared }));
        Assert.That(onB[1].Text, Is.EqualTo(
            "Card \"Waiting work\" (card-w) is no longer blocked by pull request 123 \"Add the thing\" in repo sample-repo: "
            + "pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4."));
    }

    [Test]
    public async Task Links_AreReadBackByANewBookOverTheSameData()
    {
        BlockLink link = (await _fixture.LinkAsync(W, CardBlocker(B), reason: "needs the schema")).Link!;

        LinkSnapshot read = await _fixture.NewBook().SnapshotAsync(CancellationToken.None);

        Assert.That(read.OpenOn(W).Single().Link, Is.EqualTo(link).Using<BlockLink>((left, right) =>
            left.Id == right.Id && left.Blocker == right.Blocker && left.Reason == right.Reason && left.MadeBySession == right.MadeBySession));
    }
}
