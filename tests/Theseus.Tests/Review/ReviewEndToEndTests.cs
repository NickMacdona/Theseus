using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Review;
using Theseus.Core.Transcripts;
using Theseus.Tests.Events;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Review;

/// <summary>
/// A review comment from a real event source process to a live stand-in session, through the real
/// runner, feed, thread store, mailbox, shipped hook and transcript follower; then the session's own
/// reply coming back from the source as the owner's, recognised from its transcript and not handed
/// back. The source and the session are both started with no window.
/// </summary>
[TestFixture]
[NonParallelizable]
[CancelAfter(180_000)]
public class ReviewEndToEndTests
{
    private const string SessionId = "7d7d7d7d-1111-4222-8333-444455556666";

    private const string Ask = "Please rename this method so that it says what it returns.";

    private const string Reply = "Renamed it to ThreadsFor and moved the lookup into the store as asked.";

    private static readonly string ReplyCommand =
        $"curl -s -X POST https://host.test/threads/456/comments -H 'Content-Type: application/json' -d '{{\"content\": \"{Reply}\"}}'";

    private StandInBoard _board = null!;
    private ScriptedSource _source = null!;
    private PullRequestFeed _feed = null!;
    private EventSourceHost _host = null!;
    private TranscriptFollower _transcripts = null!;
    private ReviewService _service = null!;
    private int _played;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();
        _source = new ScriptedSource();
        _played = 0;

        foreach (MessageKindInfo kind in ReviewService.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        ISystemClock clock = new SystemClock();
        CardDataStore data = new(_board.Paths.CardsRoot);
        ReviewCardLedger ledger = new(data, session => session == SessionId ? StandInBoard.Card : null, () => clock.UtcNow,
            TimeSpan.FromHours(24), 4000);

        _service = new ReviewService(new ReviewThreadStore(ReviewThreadStore.FolderIn(_board.Paths.DataDirectory)), ledger,
            _board.Mailbox, _board.Kinds, new CardLog(_board.Paths.CardsRoot), clock, _board.Paths.CardsRoot,
            ReviewDeliverFrom.Owner, TimeSpan.FromDays(14), (url, token) => _feed.FindAsync(url, token));
        _transcripts = new TranscriptFollower(_board.Paths, Path.Combine(_board.Paths.DataDirectory, "review-test-offsets.json"));
        _transcripts.Subscribe(ledger);
        _transcripts.Follow(SessionId);

        _feed = new PullRequestFeed(new PullRequestLedgerFile(PullRequestLedgerFile.PathIn(_board.Paths)), clock);
        _feed.SubscribeThreads(_service.AcceptAsync);
        _host = new EventSourceHost([_source.Source("scripted")], new PackProcessRunner(), _source.Options,
            () => WatchBook.Line([Watch()]), _feed.AcceptAsync, clock);
        _host.Start();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        _feed?.Dispose();
        _service?.Dispose();
        _source?.Dispose();
        _board?.Dispose();
    }

    [Test]
    public async Task OwnerComment_ReachesAWorkingSessionMidTurnOnceAndItsOwnReplyIsNotHandedBack()
    {
        Session.WriteScenario(Scenario(
            """{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}""",
            new JsonObject { ["type"] = "turn", ["tools"] = new JsonArray(new JsonObject
            {
                ["name"] = "Bash",
                ["input"] = new JsonObject { ["command"] = ReplyCommand },
            }) }.ToJsonString()));
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");
        await JudgeAsync();

        DateTimeOffset now = DateTimeOffset.UtcNow;
        PullRequestComment old = new(1, "Sample Owner", true, now.AddHours(-2), "An earlier point, made before the card watched.");
        PullRequestComment ask = new(2, "Sample Owner", true, now, Ask);
        await PlayAsync(Line(Thread(old, ask)), Line(Thread(old, ask)));
        await JudgeAsync();

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Session.SendRelease(SessionId);
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the comment as hook context", line => (string?)line["kind"] == "hook-context");
        await Session.WaitForHookAsync(SessionId, "the end of the first turn", line => (string?)line["event"] == "Stop");

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)context["text"], Is.EqualTo(
                $"[board:{message.Id}] Review comment on pull request 123 \"Add the thing\", src/sample/File.cs line 42 (thread 456), by the owner: {Ask}"),
                "the token comes first");
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });

        Session.SendPrompt(SessionId, "Reply to the review thread.");
        await Session.WaitForAsync("the reply turn to end", () =>
            Session.HookRuns(SessionId).Count(line => (string?)line["event"] == "Stop") >= 2 ? "ended" : null);

        PullRequestComment reply = new(3, "Sample Owner", true, DateTimeOffset.UtcNow, "\n" + Reply.Replace(" into ", "\n  into  ", StringComparison.Ordinal) + "  ");
        await PlayAsync(Line(Thread(old, ask, reply)));
        await JudgeAsync();

        ReviewCommentView judged = (await _service.ViewsAsync([StandInBoard.Card], _ => new HashSet<string>(), CancellationToken.None))
            .Single().PullRequests.Single().Threads.Single().Comments.Single(comment => comment.Id == 3);

        Assert.Multiple(() =>
        {
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty, "the session's own reply is not handed back");
            Assert.That(judged.Delivery, Is.EqualTo(ReviewDelivery.SentBySession));
            Assert.That(Session.Received(SessionId).Count(line => (string?)line["kind"] == "hook-context"), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OwnerComment_ReachesAnIdleSessionWithItsNextPrompt()
    {
        Session.WriteScenario(Scenario("""{"type":"turn","tools":[]}""", """{"type":"turn","tools":[]}"""));
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop");
        await Session.WaitForStatusAsync(SessionId, "idle");
        await JudgeAsync();

        await PlayAsync(Line(Thread(new PullRequestComment(2, "Sample Owner", true, DateTimeOffset.UtcNow, Ask))));
        await JudgeAsync();

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Assert.That(Session.Received(SessionId).Any(line => (string?)line["kind"] == "hook-context"), Is.False,
            "an idle session is not interrupted for a review comment");

        Session.SendPrompt(SessionId, "Carry on.");
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the comment as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Is.EqualTo(
                $"[board:{message.Id}] Review comment on pull request 123 \"Add the thing\", src/sample/File.cs line 42 (thread 456), by the owner: {Ask}"));
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });
    }

    [Test]
    public async Task OwnerComment_OnAPullRequestReportedUnderBothItsAddressesIsKeptOnceAndDeliveredOnce()
    {
        Session.WriteScenario(Scenario("""{"type":"turn","tools":[]}""", """{"type":"turn","tools":[]}"""));
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop");
        await Session.WaitForStatusAsync(SessionId, "idle");
        await JudgeAsync();

        PullRequestComment ask = new(2, "Sample Owner", true, DateTimeOffset.UtcNow, Ask);
        PullRequestThread canonical = Thread(ask) with
        {
            PullRequest = new PullRequestRef(123, Pr.CanonicalUrl, Pr.Title, "refs/heads/feature/sample", "refs/heads/main"),
        };
        await PlayAsync(
            Pr.Line(Pr.State()), Line(Thread(ask)),
            Pr.Line(Pr.State(url: Pr.CanonicalUrl, minute: 1)), Line(canonical));
        await JudgeAsync();

        IReadOnlyList<SessionMessage> pending = _board.Mailbox.Pending(StandInBoard.Card);
        ReviewCardView view = (await _service.ViewsAsync([StandInBoard.Card], _ => new HashSet<string>(), CancellationToken.None)).Single();

        Session.SendPrompt(SessionId, "Carry on.");
        await Session.WaitForReceivedAsync(SessionId, "the comment as hook context", line => (string?)line["kind"] == "hook-context");
        await Session.WaitForAsync("the second turn to end", () =>
            Session.HookRuns(SessionId).Count(line => (string?)line["event"] == "Stop") >= 2 ? "ended" : null);
        await JudgeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(pending, Has.Count.EqualTo(1));
            Assert.That(view.PullRequests, Has.Count.EqualTo(1));
            Assert.That(view.PullRequests[0].Threads.Single().Comments, Has.Count.EqualTo(1));
            Assert.That(Directory.GetFiles(ReviewThreadStore.FolderIn(_board.Paths.DataDirectory), "*.json"), Has.Length.EqualTo(1));
            Assert.That(Session.Received(SessionId).Count(line => (string?)line["kind"] == "hook-context"), Is.EqualTo(1));
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });
    }

    private static CardWatch Watch() => new(StandInBoard.Card, null, [], [Pr.Url]);

    private static string Scenario(params string[] steps) => $$"""{"steps":[{{string.Join(",", steps)}}]}""";

    private static PullRequestThread Thread(params PullRequestComment[] comments) =>
        new(new PullRequestRef(123, Pr.Url, Pr.Title, "refs/heads/feature/sample", "refs/heads/main"),
            456, PullRequestThreadStatus.Open, "src/sample/File.cs", 42, Pr.Head, comments);

    /// <summary>The <c>pr.thread</c> line for a thread, as the contract with an event source spells it.</summary>
    private static string Line(PullRequestThread thread)
    {
        JsonArray comments = [];

        foreach (PullRequestComment comment in thread.Comments)
        {
            comments.Add(new JsonObject
            {
                ["id"] = comment.Id,
                ["author"] = comment.Author,
                ["isOwner"] = comment.IsOwner,
                ["at"] = comment.AtUtc.ToString("O"),
                ["text"] = comment.Text,
            });
        }

        return new JsonObject
        {
            ["v"] = 1,
            ["type"] = "pr.thread",
            ["pullRequest"] = new JsonObject
            {
                ["id"] = thread.PullRequest.Id,
                ["url"] = thread.PullRequest.Url,
                ["title"] = thread.PullRequest.Title,
                ["sourceBranch"] = thread.PullRequest.SourceBranch,
                ["targetBranch"] = thread.PullRequest.TargetBranch,
            },
            ["threadId"] = thread.ThreadId,
            ["status"] = "open",
            ["file"] = thread.File,
            ["line"] = thread.Line,
            ["commit"] = thread.Commit,
            ["comments"] = comments,
        }.ToJsonString();
    }

    /// <summary>What the review feature's refresh does: the watch list, the transcripts read up to now, then delivery.</summary>
    private async Task JudgeAsync()
    {
        await _service.UpdateWatchersAsync([Watch()], await _feed.RecordsAsync(CancellationToken.None), [StandInBoard.Card], CancellationToken.None);
        await _transcripts.PumpAsync(CancellationToken.None);
        await _service.DeliverAsync(CancellationToken.None);
    }

    private async Task PlayAsync(params string[] lines)
    {
        string marker = $"Played batch {++_played}.";

        _source.Play([.. lines, Pr.Status("ok", marker)]);

        await ScriptedSource.UntilAsync($"the source to have played batch {_played}", () => _host.Statuses[0].Message == marker);

        Assert.That(_host.Statuses[0].SkippedLines, Is.Zero);
    }
}
