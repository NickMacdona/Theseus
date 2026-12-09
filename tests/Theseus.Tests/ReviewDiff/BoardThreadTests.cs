using Theseus.Core.Cards;
using Theseus.Core.Mailbox;
using Theseus.Core.Review;
using Theseus.Tests.Events;

namespace Theseus.Tests.ReviewDiff;

/// <summary>Making, keeping and sending board threads, over real files and the real mailbox.</summary>
[TestFixture]
public class BoardThreadTests
{
    private BoardRig _rig = null!;

    [SetUp]
    public void SetUp() => _rig = new BoardRig();

    [TearDown]
    public void TearDown() => _rig?.Dispose();

    [Test]
    public async Task CreateThreadAsync_KeepsThePlaceTheCommitTheSnapshotAndTheOwnersCommentAndSendsNothing()
    {
        BoardThread thread = await _rig.ThreadAsync();

        Assert.Multiple(() =>
        {
            Assert.That((thread.Id, thread.Repository, thread.File, thread.Side, thread.StartLine, thread.EndLine, thread.Commit, thread.Status),
                Is.EqualTo(("B1", BoardRig.Repo, BoardRig.File, BoardSide.New, 40, 41, Pr.Head, BoardThreadStatus.Open)));
            Assert.That(thread.Comments, Is.EqualTo(new[] { new BoardComment(1, BoardAuthor.Owner, Pr.T0, BoardRig.Ask) }));
            Assert.That(thread.Snapshot.Select(line => (line.NewLine, line.OldLine, line.Picked)), Is.EqualTo(new[]
            {
                ((int?)38, (int?)38, false), (39, 39, false), (null, 40, false), (40, null, true), (41, null, true), (42, null, false), (43, null, false), (44, 41, false),
            }), "three diff lines either side of the two picked");
            Assert.That(thread.PickedText, Is.EqualTo(new[] { "for (int index = 1; index < count; index++)", "{" }));
            Assert.That(_rig.Pending(), Is.Empty, "writing a comment does not send it");
        });
    }

    [Test]
    public async Task CreateThreadAsync_OnRemovedLinesOnlyIsOnTheOldSideWithItsOldLineNumber()
    {
        DiffFile file = BoardRig.SampleFile();
        DiffLine removed = file.Body.Hunks.Single().Lines.Single(line => line.Kind == DiffLineKind.Removed);

        BoardThread thread = await _rig.Service.CreateThreadAsync(BoardRig.Card, _rig.Folder, BoardRig.Branch, file, [removed], BoardRig.Ask, CancellationToken.None);

        Assert.That((thread.Side, thread.StartLine, thread.EndLine, BoardReviewText.Lines(thread)), Is.EqualTo((BoardSide.Old, 40, 40, "removed line 40")));
    }

    [Test]
    public async Task CreateThreadAsync_OnUncommittedChangesKeepsTheContentHashAndNoCommit()
    {
        BoardThread thread = await _rig.ThreadAsync(file: BoardRig.SampleFile(DiffSet.Uncommitted));

        Assert.That((thread.Commit, thread.ContentHash, thread.Set, BoardReviewText.At(thread)),
            Is.EqualTo(((string?)null, new string('a', 64), DiffSet.Uncommitted, "not committed yet")));
    }

    [Test]
    public void CreateThreadAsync_RefusesLinesThatAreNotNextToEachOther()
    {
        DiffFile file = BoardRig.SampleFile();
        IReadOnlyList<DiffLine> apart = [.. BoardRig.Lines(file, 38, 38), .. BoardRig.Lines(file, 43, 43)];

        BoardReviewRefusal? refusal = Assert.ThrowsAsync<BoardReviewRefusal>(() =>
            _rig.Service.CreateThreadAsync(BoardRig.Card, _rig.Folder, BoardRig.Branch, file, apart, BoardRig.Ask, CancellationToken.None));

        Assert.That(refusal!.Message, Is.EqualTo("The picked lines are not next to each other."));
    }

    [Test]
    public void CreateThreadAsync_RefusesAnEmptyComment()
    {
        Assert.ThrowsAsync<BoardReviewRefusal>(() => _rig.ThreadAsync(comment: "   "));
    }

    [Test]
    public async Task Threads_AreKeptInTheCardsOwnSectionAndReadAgainAfterARestart()
    {
        await _rig.ThreadAsync();
        await _rig.ThreadAsync("A second point about the braces here.", 42, 43);

        BoardThreadStore restarted = new(new CardDataStore(_rig.CardsRoot));
        BoardThreadFile read = await restarted.ReadAsync(BoardRig.Card, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(File.Exists(Path.Combine(_rig.CardsRoot, BoardRig.Card, "board-review.json")), Is.True);
            Assert.That(read.Threads.Select(thread => (thread.Id, thread.StartLine)), Is.EqualTo(new[] { ("B1", 40), ("B2", 42) }));
            Assert.That(read.NextNumber, Is.EqualTo(3));
            Assert.That(read.Threads[0].Snapshot, Is.EqualTo(_rig.Store.Held(BoardRig.Card)!.Threads[0].Snapshot));
        });
    }

    [Test]
    public async Task Threads_ChangedFromTheBoardAndFromToolCallsAtOnceLoseNothing()
    {
        BoardThread thread = await _rig.ThreadAsync();

        await Task.WhenAll(Enumerable.Range(0, 40).Select(number => Task.Run(() => number % 2 == 0
            ? _rig.Service.AddOwnerCommentAsync(BoardRig.Card, thread.Id, $"Owner comment number {number}.", CancellationToken.None)
            : _rig.Service.ReplyAsync(BoardRig.Card, thread.Id, $"Session reply number {number}.", BoardRig.SessionId, CancellationToken.None))));
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => _rig.ThreadAsync())));

        BoardThreadFile read = await new BoardThreadStore(new CardDataStore(_rig.CardsRoot)).ReadAsync(BoardRig.Card, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(read.Threads, Has.Count.EqualTo(11));
            Assert.That(read.Threads.Select(held => held.Id).Distinct().Count(), Is.EqualTo(11));
            Assert.That(read.Threads[0].Comments, Has.Count.EqualTo(41));
            Assert.That(read.Threads[0].Comments.Select(comment => comment.Id), Is.EqualTo(Enumerable.Range(1, 41)));
        });
    }

    [Test]
    public async Task OpenInSessionAsync_SendsOneMessageOfFactsWithThePickedLinesAndMarksTheCommentSent()
    {
        BoardThread thread = await _rig.ThreadAsync();

        SessionMessage message = await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        BoardThreadView view = (await _rig.ViewAsync()).Threads.Single();

        Assert.Multiple(() =>
        {
            Assert.That(_rig.Pending().Select(pending => pending.Id), Is.EqualTo(new[] { message.Id }));
            Assert.That((message.Kind, message.Pointer), Is.EqualTo((ReviewService.ThreadKind, (string?)null)));
            Assert.That(message.Text, Is.EqualTo(
                $"Review thread B1 by the owner on src/sample/File.cs lines 40-41 in sample-repo at commit 2222222: {BoardRig.Ask}\n"
                + "  40 +for (int index = 1; index < count; index++)\n"
                + "  41 +{"));
            Assert.That((view.Delivery, view.Comments.Single().Sent), Is.EqualTo((BoardDelivery.Waiting, true)));
        });
    }

    [Test]
    public async Task OpenInSessionAsync_SendsALaterCommentOnceAndTheWholeThreadOnlyWhenAskedAgain()
    {
        BoardThread thread = await _rig.ThreadAsync();
        await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        await _rig.Service.ReplyAsync(BoardRig.Card, thread.Id, "It skips the header row.", BoardRig.SessionId, CancellationToken.None);
        await _rig.Service.AddOwnerCommentAsync(BoardRig.Card, thread.Id, "Then say so in the name of the constant.", CancellationToken.None);

        SessionMessage later = await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        SessionMessage again = await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        string whole = await File.ReadAllTextAsync(again.Pointer!);

        Assert.Multiple(() =>
        {
            Assert.That(later.Text, Does.StartWith("Review thread B1 by the owner on src/sample/File.cs lines 40-41 in sample-repo at commit 2222222: Then say so in the name of the constant.\n"));
            Assert.That(later.Text, Does.Not.Contain(BoardRig.Ask), "the first comment was sent before");
            Assert.That(again.Text, Is.EqualTo(
                "Review thread B1 by the owner on src/sample/File.cs lines 40-41 in sample-repo at commit 2222222, open, 3 comments; the whole thread is in the file named below."));
            Assert.That(whole, Does.Contain($"- the owner, 2030-01-02 09:00 UTC: {BoardRig.Ask}")
                .And.Contain("- the session, 2030-01-02 09:00 UTC: It skips the header row.")
                .And.Contain($"Commit the diff was read at: {Pr.Head}")
                .And.Contain(">   40 +for (int index = 1; index < count; index++)")
                .And.Contain("    39  line thirty-nine"));
            Assert.That(_rig.Pending(), Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task OpenInSessionAsync_PutsACommentTooLongForAMessageInAFileAndPointsAtIt()
    {
        string longComment = string.Join(' ', Enumerable.Repeat("This sentence makes the comment longer than a message can hold.", 30));
        BoardThread thread = await _rig.ThreadAsync(longComment);

        SessionMessage message = await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo(
                "Review thread B1 by the owner on src/sample/File.cs lines 40-41 in sample-repo at commit 2222222, 1 comment: too long for a message; the whole thread is in the file named below."));
            Assert.That(message.Pointer, Is.EqualTo(Path.Combine(_rig.CardsRoot, BoardRig.Card, "review", $"board-B1-{message.Id}.txt")));
            Assert.That(File.ReadAllText(message.Pointer!), Does.Contain(longComment).And.Contain("File: src/sample/File.cs").And.Contain("Lines: lines 40-41"));
        });
    }

    [Test]
    public async Task SendAllAsync_SendsEveryThreadWithAnUnsentCommentAsOneMessageWithOneFile()
    {
        BoardThread sent = await _rig.ThreadAsync("Already sent, this one stays out of it.");
        await _rig.Service.OpenInSessionAsync(BoardRig.Card, sent.Id, CancellationToken.None);
        await _rig.ThreadAsync();
        await _rig.ThreadAsync("The braces could go, could they not?", 42, 43);

        SessionMessage? message = await _rig.Service.SendAllAsync(BoardRig.Card, CancellationToken.None);
        SessionMessage? nothing = await _rig.Service.SendAllAsync(BoardRig.Card, CancellationToken.None);
        string file = await File.ReadAllTextAsync(message!.Pointer!);
        BoardCardView view = await _rig.ViewAsync();

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo(
                "2 review threads by the owner on the board: B2 on src/sample/File.cs lines 40-41; B3 on src/sample/File.cs lines 42-43; the threads are in the file named below."));
            Assert.That(file, Does.Contain("Review thread B2 on the board, open").And.Contain("Review thread B3 on the board, open")
                .And.Contain(BoardRig.Ask).And.Contain("The braces could go, could they not?"));
            Assert.That(file, Does.Not.Contain("Review thread B1"));
            Assert.That(nothing, Is.Null, "each comment is sent once");
            Assert.That(_rig.Pending(), Has.Count.EqualTo(2));
            Assert.That((view.NotSent, view.Threads.Select(thread => thread.Delivery).Distinct().Single()), Is.EqualTo((0, BoardDelivery.Waiting)));
        });
    }

    [Test]
    public async Task SendAllAsync_WithOneThreadWaitingSendsItAsOpenInSessionDoes()
    {
        await _rig.ThreadAsync();

        SessionMessage? message = await _rig.Service.SendAllAsync(BoardRig.Card, CancellationToken.None);

        Assert.That((message!.Pointer, message.Text.StartsWith("Review thread B1 by the owner on", StringComparison.Ordinal)), Is.EqualTo(((string?)null, true)));
    }

    [Test]
    public void Several_NamesFewerDetailsRatherThanRunPastTheCap()
    {
        List<BoardThread> many = [.. Enumerable.Range(1, 60).Select(number => new BoardThread($"B{number}", BoardRig.Repo, "w", null,
            $"src/sample/deep/folder/File{number}.cs", null, DiffSet.Committed, BoardSide.New, 1, 2, Pr.Head, null, [], BoardThreadStatus.Open, Pr.T0, []))];

        string text = BoardReviewText.Several(many, SessionMessage.MaxTextLength);

        Assert.That(text, Does.StartWith("60 review threads by the owner on the board: B1, B2, ").And.EndWith("; the threads are in the file named below."));
        Assert.That(text, Has.Length.LessThanOrEqualTo(SessionMessage.MaxTextLength));
    }

    [Test]
    public async Task EveryTextTheEngineWrites_HoldsNoInstruction()
    {
        BoardThread thread = await _rig.ThreadAsync();
        string[] written =
        [
            BoardReviewText.Comments(thread, [.. thread.Comments]).Replace(BoardRig.Ask, string.Empty, StringComparison.Ordinal),
            BoardReviewText.CommentsInFile(thread, 1), BoardReviewText.WholeInFile(thread), BoardReviewText.Several([thread, thread], 1024),
            BoardReviewText.Whole(thread).Replace(BoardRig.Ask, string.Empty, StringComparison.Ordinal),
        ];

        foreach (string text in written)
        {
            Assert.That(text.ToLowerInvariant(), Does.Not.Contain("please").And.Not.Contain("you should").And.Not.Contain("you must")
                .And.Not.Contain(" reply").And.Not.Contain("address ").And.Not.Contain(" fix").And.Not.Contain("respond"), text);
        }
    }

    [Test]
    public async Task ViewAsync_SaysWhereTheOwnersSideStandsFromNotSentToReplied()
    {
        BoardThread thread = await _rig.ThreadAsync();
        BoardDelivery notSent = (await _rig.ViewAsync()).Threads.Single().Delivery;

        SessionMessage message = await _rig.Service.OpenInSessionAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        BoardDelivery waiting = (await _rig.ViewAsync()).Threads.Single().Delivery;

        _rig.Mailbox.ClaimOne(message.Id, BoardRig.SessionId, HookEvents.UserPromptSubmit, _rig.Clock.UtcNow);
        BoardDelivery handed = (await _rig.ViewAsync()).Threads.Single().Delivery;

        _rig.Mailbox.Confirm(message.Id, _rig.Clock.UtcNow);
        BoardDelivery seen = (await _rig.ViewAsync()).Threads.Single().Delivery;

        await _rig.Service.ReplyAsync(BoardRig.Card, thread.Id, "It skips the header row.", BoardRig.SessionId, CancellationToken.None);
        BoardCardView replied = await _rig.ViewAsync();

        await _rig.Service.MarkReadAsync(BoardRig.Card, [thread.Id], CancellationToken.None);
        BoardCardView read = await _rig.ViewAsync();

        Assert.Multiple(() =>
        {
            Assert.That(new[] { notSent, waiting, handed, seen, replied.Threads.Single().Delivery }, Is.EqualTo(new[]
            {
                BoardDelivery.NotSent, BoardDelivery.Waiting, BoardDelivery.Handed, BoardDelivery.Seen, BoardDelivery.Replied,
            }));
            Assert.That((replied.Unread, read.Unread), Is.EqualTo((1, 0)));
        });
    }

    [Test]
    public async Task ViewAsync_OfAnUnchangedCardIsEqualToTheOneBefore()
    {
        await _rig.ThreadAsync();

        Assert.That(await _rig.ViewAsync(), Is.EqualTo(await _rig.ViewAsync()));
    }

    [Test]
    public async Task ResolveAsync_ThenReopenAsync_ChangeOnlyTheStatus()
    {
        BoardThread thread = await _rig.ThreadAsync();

        BoardThread resolved = await _rig.Service.ResolveAsync(BoardRig.Card, thread.Id, BoardAuthor.Owner, null, null, CancellationToken.None);
        BoardThread reopened = await _rig.Service.ReopenAsync(BoardRig.Card, thread.Id, CancellationToken.None);

        Assert.That((resolved.Status, reopened.Status, reopened.Comments.Count), Is.EqualTo((BoardThreadStatus.Resolved, BoardThreadStatus.Open, 1)));
    }
}
