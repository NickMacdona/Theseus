using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;
using Theseus.Core.Review;
using Theseus.Tests.Events;

namespace Theseus.Tests.Review;

[TestFixture]
public class ReviewServiceTests
{
    private const string Ask = "Please rename this method so that it says what it returns.";

    private const string Reply = "Renamed it to ThreadsFor and moved the lookup into the store as asked.";

    private ReviewRig _rig = null!;

    [SetUp]
    public void SetUp() => _rig = new ReviewRig();

    [TearDown]
    public void TearDown() => _rig.Dispose();

    [Test]
    public async Task AcceptAsync_KeepsARepeatedThreadOnceAndWritesOnlyWhenItChanged()
    {
        int changes = 0;
        _rig.Service.Changed += () => changes++;
        PullRequestThread thread = ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5));

        await _rig.SendAsync(thread);
        string file = _rig.Store.FileFor(ReviewThreadStore.KeyFor(Pr.Url));
        DateTime written = File.GetLastWriteTimeUtc(file);
        await _rig.SendAsync(thread);
        await _rig.SendAsync(thread with { PullRequest = thread.PullRequest with { Url = Pr.Url + "/" } });

        Assert.Multiple(() =>
        {
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(File.GetLastWriteTimeUtc(file), Is.EqualTo(written));
            Assert.That(_rig.Store.PullRequests.Single().Threads.Single().Comments.Single().Text, Is.EqualTo(Ask));
        });
    }

    [Test]
    public async Task AcceptAsync_UpdatesAChangedThreadInPlace()
    {
        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5)));
        await _rig.SendAsync(ReviewRig.Thread(status: PullRequestThreadStatus.Resolved,
            comments: [ReviewRig.Owner(1, Ask, 5), ReviewRig.Colleague(2, "Agreed, the new name reads better.", 6)]) with { Line = 44 });

        StoredReviewThread thread = _rig.Store.PullRequests.Single().Threads.Single();

        Assert.Multiple(() =>
        {
            Assert.That(thread.Status, Is.EqualTo(PullRequestThreadStatus.Resolved));
            Assert.That(thread.Line, Is.EqualTo(44));
            Assert.That(thread.Comments.Select(comment => comment.Id), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(thread.ResolvedSeenUtc, Is.EqualTo(Pr.T0));
        });
    }

    [Test]
    public async Task DeliverAsync_HandsANewOwnerCommentOnceToEachWatchingCard()
    {
        await _rig.WatchAsync((ReviewRig.Card, Pr.Url), (ReviewRig.OtherCard, Pr.Url));
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        PullRequestThread thread = ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5));

        await _rig.SendAsync(thread);
        int first = await _rig.DeliverAsync();
        await _rig.SendAsync(thread);
        await _rig.WatchAsync((ReviewRig.Card, Pr.Url), (ReviewRig.OtherCard, Pr.Url));
        int second = await _rig.DeliverAsync();

        const string expected = $"Review comment on pull request 123 \"Add the thing\", {ReviewRig.File} line 42 (thread 456), by the owner: {Ask}";

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((first, second), Is.EqualTo((2, 0)));
            Assert.That(_rig.Pending(ReviewRig.Card).Select(message => (message.Kind, message.Text)),
                Is.EqualTo(new[] { (ReviewService.CommentKind, expected) }));
            Assert.That(_rig.Pending(ReviewRig.OtherCard).Select(message => message.Text), Is.EqualTo(new[] { expected }));
            Assert.That(await _rig.LogAsync(), Is.EqualTo(new[] { ("review", expected, (string?)Pr.Url) }));
        });
    }

    [Test]
    public async Task DeliverAsync_HandsOverTheFirstThreadOfAPullRequestThatHadNone()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddHours(3);

        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 180)));
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending().Single().Text, Does.EndWith(Ask));
    }

    [Test]
    public async Task DeliverAsync_DoesNotHandOverWhatAThreadHeldBeforeTheCardWatched()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(1);

        await _rig.SendAsync(ReviewRig.Thread(comments: [ReviewRig.Owner(1, Ask, -600), ReviewRig.Colleague(2, "Seconded, it reads oddly as it is.", -590)]));
        await _rig.DeliverAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(30);
        await _rig.SendAsync(ReviewRig.Thread(comments: [ReviewRig.Owner(1, Ask, -600), ReviewRig.Colleague(2, "Seconded, it reads oddly as it is.", -590),
            ReviewRig.Owner(3, "And please add a test for the empty case too.", 30)]));
        await _rig.DeliverAsync();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_rig.Pending().Select(message => message.Text), Has.Exactly(1).EndsWith("add a test for the empty case too."));
            Assert.That((await _rig.CommentAsync(1)).Delivery, Is.EqualTo(ReviewDelivery.BeforeWatching));
            Assert.That((await _rig.CommentAsync(2)).Delivery, Is.EqualTo(ReviewDelivery.BeforeWatching));
        });
    }

    [Test]
    public async Task DeliverAsync_DoesNotHandOverCommentsTheBoardHeldWhenTheCardBeganWatching()
    {
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5)));
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(6);

        await _rig.WatchAsync();
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending(), Is.Empty);
        Assert.That((await _rig.CommentAsync(1)).Delivery, Is.EqualTo(ReviewDelivery.BeforeWatching));
    }

    [Test]
    public async Task DeliverAsync_UnderOwnerSkipsAColleaguesComment()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);

        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Colleague(1, "Could this use the shared helper instead?", 5)));
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending(), Is.Empty);
        Assert.That((await _rig.CommentAsync(1)).Delivery, Is.EqualTo(ReviewDelivery.NotFromOwner));
    }

    [Test]
    public async Task DeliverAsync_UnderEveryoneHandsOverAColleaguesComment()
    {
        using ReviewRig rig = new(ReviewDeliverFrom.Everyone);
        await rig.WatchAsync();
        rig.Clock.UtcNow = Pr.T0.AddMinutes(5);

        await rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Colleague(1, "Could this use the shared helper instead?", 5)));
        await rig.DeliverAsync();

        Assert.That(rig.Pending().Single().Text, Is.EqualTo(
            $"Review comment on pull request 123 \"Add the thing\", {ReviewRig.File} line 42 (thread 456), by {ReviewRig.ColleagueName}: Could this use the shared helper instead?"));
    }

    [Test]
    public async Task DeliverAsync_HandsOverAResolutionOnceAndNotOneSeenAtFirstSight()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await _rig.SendAsync(ReviewRig.Thread(threadId: 456, comments: ReviewRig.Owner(1, Ask, -600)));
        await _rig.SendAsync(ReviewRig.Thread(threadId: 789, status: PullRequestThreadStatus.Resolved, comments: ReviewRig.Owner(2, "An old thread.", -600)));
        await _rig.DeliverAsync();

        _rig.Clock.UtcNow = Pr.T0.AddMinutes(10);
        PullRequestThread resolved = ReviewRig.Thread(threadId: 456, status: PullRequestThreadStatus.Resolved, comments: ReviewRig.Owner(1, Ask, -600));
        await _rig.SendAsync(resolved);
        await _rig.DeliverAsync();
        await _rig.SendAsync(resolved);
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending().Select(message => (message.Kind, message.Text)), Is.EqualTo(new[]
        {
            (ReviewService.ResolvedKind, $"Review thread 456 on pull request 123 ({ReviewRig.File} line 42) was resolved."),
        }));
    }

    [Test]
    public async Task DeliverAsync_PutsAThreadTooLongForAMessageWholeInAFileAndPointsAtIt()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        string longText = string.Join(" ", Enumerable.Repeat("This sentence makes the comment long.", 40));

        await _rig.SendAsync(ReviewRig.Thread(comments: [ReviewRig.Colleague(1, "First, a colleague asked about this line.", 1), ReviewRig.Owner(2, longText, 5)]));
        await _rig.DeliverAsync();

        SessionMessage message = _rig.Pending().Single();
        string detail = await File.ReadAllTextAsync(message.Pointer!);

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo(
                $"Review comment on pull request 123 \"Add the thing\", {ReviewRig.File} line 42 (thread 456), by the owner, is too long for a message; the whole thread is in the file named below."));
            Assert.That(message.Pointer, Does.StartWith(Path.Combine(_rig.CardsRoot, ReviewRig.Card, "review")));
            Assert.That(detail, Is.EqualTo(
                $"Review thread 456 on pull request 123 \"Add the thing\", {ReviewRig.File} line 42, at commit 2222222, open, 2 comments, oldest first:\n"
                + $"- {ReviewRig.ColleagueName}, 2030-01-02 09:01 UTC: First, a colleague asked about this line.\n"
                + $"- the owner ({ReviewRig.OwnerName}), 2030-01-02 09:05 UTC: {longText}"));
        });
    }

    [Test]
    public async Task DeliverAsync_DoesNotHandASessionItsOwnReplyEvenReformatted()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        _rig.SessionSent(ReviewRig.SessionId, new JsonObject
        {
            ["command"] = $"curl -s -X POST https://host.test/threads/456/comments -d '{{\"content\": \"{Reply}\"}}'",
        });

        _rig.Clock.UtcNow = Pr.T0.AddMinutes(6);
        string reformatted = "  " + Reply.Replace(" the store", "\n\n  the   store", StringComparison.Ordinal).ToUpperInvariant() + "\n";
        await _rig.SendAsync(ReviewRig.Thread(comments: [ReviewRig.Owner(1, Ask, -600), ReviewRig.Owner(2, reformatted, 6)]));
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending(), Is.Empty);
        Assert.That((await _rig.CommentAsync(2)).Delivery, Is.EqualTo(ReviewDelivery.SentBySession));
    }

    [Test]
    public async Task DeliverAsync_HandsOverAnOwnerCommentThatMatchesNothingTheSessionSent()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        _rig.SessionSent(ReviewRig.SessionId, new JsonObject { ["content"] = Reply });

        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, "Renamed is good, but the store should not know about cards.", 6)));
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending().Single().Text, Does.EndWith("the store should not know about cards."));
    }

    [Test]
    public async Task DeliverAsync_NeverTakesAShortCommentForAnEcho()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        _rig.SessionSent(ReviewRig.SessionId, new JsonObject { ["content"] = "ok", ["command"] = "echo ok\nok" });

        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, "ok", 6)));
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending().Single().Text, Does.EndWith("by the owner: ok"));
    }

    [Test]
    public async Task DeliverAsync_DoesNotHandAnotherCardsSessionReplyToACardAsTheOwners()
    {
        await _rig.WatchAsync((ReviewRig.Card, Pr.Url), (ReviewRig.OtherCard, Pr.Url));
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        _rig.SessionSent(ReviewRig.OtherSessionId, new JsonObject { ["body"] = Reply });

        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Reply, 6)));
        await _rig.DeliverAsync();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(_rig.Pending(ReviewRig.Card), Is.Empty);
            Assert.That(_rig.Pending(ReviewRig.OtherCard), Is.Empty);
            Assert.That((await _rig.CommentAsync(1, ReviewRig.Card)).OtherCard, Is.EqualTo(ReviewRig.OtherCard));
            Assert.That((await _rig.CommentAsync(1, ReviewRig.OtherCard)).Delivery, Is.EqualTo(ReviewDelivery.SentBySession));
        });
    }

    [Test]
    public async Task DeliverAsync_ForgetsWhatTheSessionSentOnceTheWindowHasPassed()
    {
        await _rig.WatchAsync();
        _rig.SessionSent(ReviewRig.SessionId, new JsonObject { ["content"] = Reply });
        _rig.Clock.UtcNow = Pr.T0.AddHours(25);

        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Reply, 25 * 60)));
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Restart_WithTheSameDataFolderDeliversNothingTwiceAndStillKnowsTheSessionsReplies()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        PullRequestThread thread = ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5));
        await _rig.SendAsync(thread);
        await _rig.DeliverAsync();
        _rig.SessionSent(ReviewRig.SessionId, new JsonObject { ["content"] = Reply });
        await _rig.DeliverAsync();

        using ReviewRig restarted = _rig.Restart();
        await restarted.WatchAsync();
        await restarted.SendAsync(thread);
        await restarted.DeliverAsync();
        restarted.Clock.UtcNow = Pr.T0.AddMinutes(8);
        await restarted.SendAsync(thread with { Comments = [ReviewRig.Owner(1, Ask, 5), ReviewRig.Owner(2, Reply, 7), ReviewRig.Owner(3, "Thanks, that is what I meant.", 8)] });
        await restarted.DeliverAsync();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(restarted.Pending().Select(message => message.Text), Is.EqualTo(new[]
            {
                $"Review comment on pull request 123 \"Add the thing\", {ReviewRig.File} line 42 (thread 456), by the owner: {Ask}",
                $"Review comment on pull request 123 \"Add the thing\", {ReviewRig.File} line 42 (thread 456), by the owner: Thanks, that is what I meant.",
            }));
            Assert.That((await restarted.CommentAsync(2)).Delivery, Is.EqualTo(ReviewDelivery.SentBySession));
        });
    }

    [Test]
    public async Task UpdateWatchersAsync_DropsTheThreadsOfAPullRequestClosedLongerThanTheRetention()
    {
        PullRequestLedger ledger = new();
        PullRequestRecord merged = ledger.Apply(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge)).Record;
        PullRequestRecord active = ledger.Apply(Pr.State(id: 124, url: Pr.Url.Replace("123", "124", StringComparison.Ordinal))).Record;
        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 0)));
        await _rig.SendAsync(ReviewRig.Thread(pullRequest: ReviewRig.PullRequest(124, active.State.PullRequest.Url), comments: ReviewRig.Owner(1, Ask, 0)));
        string mergedFile = _rig.Store.FileFor(merged.Key);

        _rig.Clock.UtcNow = Pr.T0.AddDays(13);
        await _rig.Service.UpdateWatchersAsync([], [merged, active], [], CancellationToken.None);
        bool keptWithinRetention = File.Exists(mergedFile);
        _rig.Clock.UtcNow = Pr.T0.AddDays(15);
        await _rig.Service.UpdateWatchersAsync([], [merged, active], [], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(keptWithinRetention, Is.True);
            Assert.That(File.Exists(mergedFile), Is.False);
            Assert.That(_rig.Store.PullRequests.Select(pullRequest => pullRequest.Id), Is.EqualTo(new[] { 124 }));
        });
    }

    [Test]
    public async Task AcceptAsync_KeepsOnePullRequestReportedUnderTwoAddressesOnceAndDeliversEachCommentOnce()
    {
        PullRequestLedger ledger = new();
        ledger.Apply(Pr.State());
        PullRequestRecord record = ledger.Apply(Pr.State(url: Pr.CanonicalUrl, minute: 1)).Record;
        using ReviewRig rig = new(ledger: ledger);
        CardWatch[] watches = [new(ReviewRig.Card, null, [], [Pr.Url]), new(ReviewRig.OtherCard, null, [], [Pr.CanonicalUrl])];

        await rig.Service.UpdateWatchersAsync(watches, [record], [ReviewRig.Card, ReviewRig.OtherCard], CancellationToken.None);
        rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5)));
        await rig.SendAsync(ReviewRig.Thread(pullRequest: ReviewRig.PullRequest(url: Pr.CanonicalUrl), comments: ReviewRig.Owner(1, Ask, 5)));
        await rig.Service.UpdateWatchersAsync(watches, [record], [ReviewRig.Card, ReviewRig.OtherCard], CancellationToken.None);
        await rig.DeliverAsync();

        Assert.Multiple(() =>
        {
            Assert.That(rig.Store.PullRequests.Select(pullRequest => pullRequest.Key), Is.EqualTo(new[] { record.Key }));
            Assert.That(rig.Store.PullRequests.Single().Urls, Is.EqualTo(new[] { Pr.Url, Pr.CanonicalUrl }));
            Assert.That(Directory.GetFiles(rig.Store.Folder, "*.json"), Is.EqualTo(new[] { rig.Store.FileFor(record.Key) }));
            Assert.That(rig.Pending(ReviewRig.Card), Has.Count.EqualTo(1));
            Assert.That(rig.Pending(ReviewRig.OtherCard), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task UpdateWatchersAsync_FoldsThreadsKeptByAddressIntoThePullRequestOnceTheLedgerHasIt()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5)));
        await _rig.SendAsync(ReviewRig.Thread(pullRequest: ReviewRig.PullRequest(url: Pr.CanonicalUrl), comments: ReviewRig.Owner(1, Ask, 5)));
        await _rig.DeliverAsync();
        int keptByAddress = _rig.Store.PullRequests.Count;
        PullRequestLedger ledger = new();
        ledger.Apply(Pr.State());
        PullRequestRecord record = ledger.Apply(Pr.State(url: Pr.CanonicalUrl, minute: 1)).Record;

        await _rig.Service.UpdateWatchersAsync([new CardWatch(ReviewRig.Card, null, [], [Pr.Url])], [record], [ReviewRig.Card], CancellationToken.None);
        await _rig.DeliverAsync();

        Assert.Multiple(() =>
        {
            Assert.That(keptByAddress, Is.EqualTo(2));
            Assert.That(_rig.Store.PullRequests.Select(pullRequest => pullRequest.Key), Is.EqualTo(new[] { record.Key }));
            Assert.That(Directory.GetFiles(_rig.Store.Folder, "*.json"), Is.EqualTo(new[] { _rig.Store.FileFor(record.Key) }));
            Assert.That(_rig.Pending(), Has.Count.EqualTo(1), "the comment already delivered under one address is not delivered again");
        });
    }

    [Test]
    public async Task UpdateWatchersAsync_FindsTheCardsWatchingThroughTheLedgerByBranch()
    {
        PullRequestRecord record = new PullRequestLedger().Apply(Pr.State(url: Pr.CanonicalUrl)).Record;
        CardWatch byBranch = new(ReviewRig.Card, "feature/sample", [new WatchedRepo(Pr.Repo, "https://example.test/sample-org/sample-repo")], []);

        await _rig.Service.UpdateWatchersAsync([byBranch], [record], [ReviewRig.Card], CancellationToken.None);
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await _rig.SendAsync(ReviewRig.Thread(pullRequest: ReviewRig.PullRequest(url: Pr.CanonicalUrl), comments: ReviewRig.Owner(1, Ask, 5)));
        await _rig.Service.UpdateWatchersAsync([byBranch], [record], [ReviewRig.Card], CancellationToken.None);
        await _rig.DeliverAsync();

        Assert.That(_rig.Pending().Single().Text, Does.EndWith(Ask));
    }

    [Test]
    public async Task ViewsAsync_ShowsACommentWhoseMessageExpiredUnclaimedAsExpiredNotDelivered()
    {
        // The real time: the mailbox prunes what it set aside by the age of its files.
        DateTimeOffset start = DateTimeOffset.UtcNow;
        using ReviewRig rig = new(clock: new Pr.Clock { UtcNow = start });
        await rig.WatchAsync();
        rig.Clock.UtcNow = start.AddMinutes(5);
        await rig.SendAsync(ReviewRig.Thread(comments: new PullRequestComment(1, ReviewRig.OwnerName, true, start.AddMinutes(5), Ask)));
        await rig.DeliverAsync();
        ReviewDelivery queued = (await rig.CommentAsync(1)).Delivery;

        rig.Clock.UtcNow = start.Add(ReviewService.Lifetime).AddMinutes(6);
        ReviewDelivery pastItsTime = (await rig.CommentAsync(1)).Delivery;
        rig.Mailbox.Sweep(rig.Clock.UtcNow);
        ReviewCardView swept = await rig.ViewAsync();

        Assert.Multiple(() =>
        {
            Assert.That(queued, Is.EqualTo(ReviewDelivery.Waiting));
            Assert.That(pastItsTime, Is.EqualTo(ReviewDelivery.Expired));
            Assert.That(rig.Pending(), Is.Empty);
            Assert.That(swept.PullRequests.Single().Threads.Single().Comments.Single().Delivery, Is.EqualTo(ReviewDelivery.Expired));
            Assert.That(swept.OwnerWaiting, Is.False);
            Assert.That(ReviewCommentView.Word(ReviewDelivery.Expired), Is.EqualTo("not delivered: expired before a session took it"));
        });
    }

    [Test]
    public async Task ViewsAsync_CountsOpenThreadsAndSaysWhenAnOwnersCommentIsStillQueued()
    {
        await _rig.WatchAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await _rig.SendAsync(ReviewRig.Thread(threadId: 1, comments: ReviewRig.Owner(1, Ask, -600)));
        await _rig.SendAsync(ReviewRig.Thread(threadId: 2, comments: ReviewRig.Owner(2, "Old.", -600)));
        await _rig.SendAsync(ReviewRig.Thread(threadId: 3, status: PullRequestThreadStatus.Resolved, comments: ReviewRig.Owner(3, "Old too.", -600)));
        await _rig.DeliverAsync();
        ReviewCardView quiet = await _rig.ViewAsync();

        await _rig.SendAsync(ReviewRig.Thread(threadId: 2, comments: [ReviewRig.Owner(2, "Old.", -600), ReviewRig.Owner(4, "One more thing on this line.", 5)]));
        await _rig.DeliverAsync();
        ReviewCardView queued = await _rig.ViewAsync();

        _rig.Mailbox.Claim(ReviewRig.Card, ReviewRig.SessionId, HookEvents.UserPromptSubmit, _rig.Clock.UtcNow);
        ReviewCardView handed = await _rig.ViewAsync();

        Assert.Multiple(() =>
        {
            Assert.That((quiet.OpenThreads, quiet.OwnerWaiting), Is.EqualTo((2, false)));
            Assert.That((queued.OpenThreads, queued.OwnerWaiting), Is.EqualTo((2, true)));
            Assert.That((handed.OpenThreads, handed.OwnerWaiting), Is.EqualTo((2, false)));
            Assert.That(handed.PullRequests.Single().Threads.Select(thread => thread.ThreadId), Is.EqualTo(new[] { 1, 2, 3 }), "open first");
            Assert.That(handed.PullRequests.Single().Threads[1].Comments[1].Delivery, Is.EqualTo(ReviewDelivery.Delivered));
            Assert.That(quiet, Is.EqualTo(quiet with { }).And.Not.SameAs(quiet with { }));
        });
    }

    [Test]
    public async Task SendThreadAsync_SendsTheWholeThreadAgainAsAFreshMessage()
    {
        await _rig.WatchAsync();
        await _rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, -600)));
        await _rig.DeliverAsync();

        SessionMessage? first = await _rig.Service.SendThreadAsync(ReviewRig.Card, Pr.Url, 456, CancellationToken.None);
        SessionMessage? second = await _rig.Service.SendThreadAsync(ReviewRig.Card, Pr.Url, 456, CancellationToken.None);
        SessionMessage? missing = await _rig.Service.SendThreadAsync(ReviewRig.Card, Pr.Url, 999, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(first!.Kind, Is.EqualTo(ReviewService.ThreadKind));
            Assert.That(first.Text, Is.EqualTo(
                $"Review thread 456 on pull request 123 \"Add the thing\", {ReviewRig.File} line 42, at commit 2222222, open, 1 comment:\n"
                + $"- the owner ({ReviewRig.OwnerName}), 2030-01-01 23:00 UTC: {Ask}"));
            Assert.That(second!.Id, Is.Not.EqualTo(first.Id));
            Assert.That(missing, Is.Null);
            Assert.That(_rig.Pending(), Has.Count.EqualTo(2));
        });
    }
}
