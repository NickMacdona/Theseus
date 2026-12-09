using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Features.Review;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Review;
using Theseus.Core.Streams;
using Theseus.Core.Transcripts;
using Theseus.Tests.Events;
using Theseus.Tests.Pack;
using Theseus.Tests.StandIn;
using Theseus.Tests.Streams;

namespace Theseus.Tests.ReviewDiff;

/// <summary>
/// Review on the board from end to end: a card with a stream over a sandbox repository and a live
/// stand-in session. The owner's side goes through the window's view model, which is what the
/// buttons call; the session's side through the real tool server; delivery through the real mailbox
/// and shipped hook; mirroring through the real pack action runner and the review test pack, whose
/// action reports the mirrored thread back through its scripted event source. Nothing opens a window.
/// </summary>
[TestFixture]
[NonParallelizable]
[CancelAfter(240_000)]
public class BoardReviewEndToEndTests
{
    private const string SessionId = "4b4b4b4b-1111-4222-8333-444455556666";
    private const string Branch = "sample/sample-card";
    private const string Ask = "Why does this start at gamma rather than at alpha?";
    private const string Reply = "Alpha and beta are headers, so the loop skips them; I will name that.";

    private StandInBoard _board = null!;
    private GitSandbox _git = null!;
    private ScriptedSource _source = null!;
    private PullRequestFeed _feed = null!;
    private EventSourceHost _host = null!;
    private TranscriptFollower _transcripts = null!;
    private ReviewService _hostReview = null!;
    private BoardReviewService _service = null!;
    private McpHttpServer _server = null!;
    private IReadOnlyList<IMcpTool> _tools = null!;
    private DiffReviewViewModel _window = null!;
    private Workstream _card = null!;
    private string _worktree = null!;
    private string _mirrorRecord = null!;
    private int _played;

    private StandInSession Session => _board.Session;

    [SetUp]
    public async Task SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();
        _git = new GitSandbox();
        _source = new ScriptedSource();
        _played = 0;

        foreach (MessageKindInfo kind in ReviewService.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        ISystemClock clock = new SystemClock();
        CardDataStore data = new(_board.Paths.CardsRoot);
        CardLog log = new(_board.Paths.CardsRoot);

        _git.CreateRepo(Pr.Repo);
        _card = new Workstream(StandInBoard.Card, "Sample card", "#208DD7", false, Session.WorkingDirectory, [], "Carry on.", 0,
            "Doing", false, false, false, null, [], null, DateTimeOffset.UtcNow);
        StreamService streams = new(new StreamSetup.Ready(_git.Worktrees, _git.Clones, "sample/", ["main"], _git.Executable), _git.Runner,
            data, log, new StreamBook(), () => DateTimeOffset.UtcNow);
        streams.Book.SetCards([_card]);
        await streams.LoadStreamsAsync(CancellationToken.None);
        Assert.That((await streams.SaveAsync(_card, Branch, [Pr.Repo], CancellationToken.None)).Problems, Is.Empty);
        _worktree = StreamPaths.Worktree(_git.Worktrees, StandInBoard.Card, Pr.Repo);
        ReviewDiffRepo.Write(_worktree, "src/Loop.cs", "alpha\nbeta\ngamma\ndelta\nepsilon\n");
        _git.Git(_worktree, "add", "-A");
        _git.Git(_worktree, "commit", "-m", "Loop");

        PackManifest pack = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("review"))).Manifest;
        ReviewCardLedger ledger = new(data, session => session == SessionId ? StandInBoard.Card : null, () => clock.UtcNow, TimeSpan.FromHours(24), 4000);

        _mirrorRecord = Path.Combine(_git.Root, "mirror-payloads.jsonl");
        _feed = new PullRequestFeed(new PullRequestLedgerFile(PullRequestLedgerFile.PathIn(_board.Paths)), clock);
        _service = new BoardReviewService(new BoardThreadStore(data), new DiffReader(_git.Runner, data, ["main"], DiffLimits.Default),
            _board.Mailbox, _board.Kinds, log, clock, _board.Paths.CardsRoot,
            new BoardMirroring(new PackBinding.Loaded(pack), new PackActionRunner(new Dictionary<string, string>
            {
                ["THESEUS_EVENTS_PLAY"] = _source.PlayFile,
                ["THESEUS_MIRROR_RECORD"] = _mirrorRecord,
            }), new BoardRig.FixedWatchList([Watch()]), _feed, ledger));
        _hostReview = new ReviewService(new ReviewThreadStore(ReviewThreadStore.FolderIn(_board.Paths.DataDirectory)), ledger,
            _board.Mailbox, _board.Kinds, log, clock, _board.Paths.CardsRoot, ReviewDeliverFrom.Owner, TimeSpan.FromDays(14),
            (url, token) => _feed.FindAsync(url, token), _service.WasMirrored);
        _transcripts = new TranscriptFollower(_board.Paths, Path.Combine(_board.Paths.DataDirectory, "board-review-test-offsets.json"));
        _transcripts.Subscribe(ledger);
        _transcripts.Follow(SessionId);
        _feed.SubscribeThreads(_hostReview.AcceptAsync);
        _host = new EventSourceHost([pack.EventSources.Single()], new PackProcessRunner(), _source.Options,
            () => WatchBook.Line([Watch()]), _feed.AcceptAsync, clock);
        _host.Start();

        _tools = BoardReviewTools.Create(_service, card => BoardQueue.Of(_board.Mailbox, card, DateTimeOffset.UtcNow));
        _server = new McpHttpServer(new McpHandler(_tools, sessionId => new McpSession(sessionId, StandInBoard.Card, "Sample card")), FreePort());
        Assert.That(_server.Start(), Is.True, "the tool server could not listen on localhost");

        _window = new DiffReviewViewModel(_service, _card, card => BoardQueue.Of(_board.Mailbox, card, DateTimeOffset.UtcNow), HostView,
            () => DateTimeOffset.UtcNow, TimeSpan.FromDays(7), TimeZoneInfo.Utc);
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        _board?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        _feed?.Dispose();
        _hostReview?.Dispose();
        _service?.Dispose();
        _source?.Dispose();
        _git?.Dispose();
    }

    [Test]
    public async Task Thread_ReachesAWorkingSessionMidTurnOnceIsRepliedToGoesOutdatedAndIsMirroredWithoutComingBack()
    {
        Session.WriteScenario(Scenario(
            """{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}""",
            new JsonObject
            {
                ["type"] = "call-tool-server",
                ["name"] = BoardReviewTools.ReplyName,
                ["arguments"] = new JsonObject { ["thread"] = "B1", ["text"] = Reply },
            }.ToJsonString(),
            new JsonObject { ["type"] = "call-tool-server", ["name"] = BoardReviewTools.ListName, ["arguments"] = new JsonObject() }.ToJsonString()));
        await LaunchAsync();
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        DiffThreadViewModel thread = await CommentAsync();
        string head = _git.Head(_worktree);
        bool sentBefore = _board.Mailbox.Pending(StandInBoard.Card).Count > 0;
        string stateBefore = thread.State;

        await _window.OpenInSessionAsync(thread);
        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        string stateSent = thread.State;

        Session.SendRelease(SessionId);
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the thread as hook context", line => (string?)line["kind"] == "hook-context");
        await StopAsync(1);

        Assert.Multiple(() =>
        {
            Assert.That((sentBefore, stateBefore, stateSent), Is.EqualTo((false, "open, not sent", "open, sent, waiting for a session turn")));
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)context["text"], Is.EqualTo(
                $"[board:{message.Id}] Review thread B1 by the owner on src/Loop.cs lines 3-4 in sample-repo at commit {head[..7]}: {Ask}\n"
                + "   3 +gamma\n"
                + "   4 +delta"), "the token comes first");
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });

        Session.SendPrompt(SessionId, "Carry on.");
        await StopAsync(2);
        JsonObject replied = ToolResult(BoardReviewTools.ReplyName, 0);
        await _window.RefreshThreadsAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(((string?)replied["thread"], (int?)replied["commentId"], (string?)replied["status"]), Is.EqualTo(("B1", (int?)2, "open")));
            Assert.That(thread.Comments.Cast<DiffCommentItem>().Select(comment => (comment.Text, comment.IsOwner)), Is.EqualTo(new[] { (Ask, true), (Reply, false) }));
            Assert.That(thread.State, Is.EqualTo("open, replied"));
            Assert.That(thread.IsOutdated, Is.False);
        });

        ReviewDiffRepo.Write(_worktree, "src/Loop.cs", "alpha\nbeta\ngamma, after the headers\ndelta\nepsilon\n");
        _git.Git(_worktree, "commit", "-am", "Name the headers");
        await _window.RefreshThreadsAsync(CancellationToken.None);
        Session.SendPrompt(SessionId, "Carry on.");
        await StopAsync(3);
        JsonObject listed = ToolResult(BoardReviewTools.ListName, 0)["threads"]!.AsArray().Single()!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(thread.IsOutdated, Is.True);
            Assert.That(thread.State, Is.EqualTo("open, replied, outdated: the code at these lines has changed"));
            Assert.That(((string?)listed["position"], listed["comments"]!.AsArray().Count), Is.EqualTo(("outdated", 2)), "the session is told the same");
            Assert.That(thread.CanMirror, Is.False);
            Assert.That(thread.MirrorWhy, Is.EqualTo("This card watches no active pull request from sample/sample-card in sample-repo."));
        });

        await PlayAsync(Pr.Line(Pr.State(sourceBranch: "refs/heads/" + Branch)));
        await JudgeAsync();
        await _window.RefreshThreadsAsync(CancellationToken.None);
        bool canMirror = thread.CanMirror;

        await _window.MirrorAsync(thread);
        await ScriptedSource.UntilAsync("the mirrored thread to come back from the host", () => HostView() is { PullRequests.Count: > 0 } view
            && view.PullRequests[0].Threads.Any(reported => reported.ThreadId == 900));
        int sent = await JudgeAsync();
        await _window.RefreshThreadsAsync(CancellationToken.None);

        JsonObject payload = JsonNode.Parse(File.ReadAllLines(_mirrorRecord).Single())!.AsObject();
        List<ReviewDelivery> echoed = [.. HostView()!.PullRequests.Single().Threads.Single().Comments.Select(comment => comment.Delivery)];

        Assert.Multiple(() =>
        {
            Assert.That(canMirror, Is.True);
            Assert.That(thread.Outcome, Is.EqualTo("Mirrored to pull request 123: posted 2"));
            Assert.That(thread.State, Is.EqualTo(
                "open, replied, outdated: the code at these lines has changed, mirrored to pull request 123 (host thread 900 on pull request 123)"));
            Assert.That(((string?)payload["pullRequest"]!["url"], (string?)payload["pullRequest"]!["repo"], (int?)payload["pullRequest"]!["id"]),
                Is.EqualTo((Pr.Url, Pr.Repo, (int?)123)));
            Assert.That(((string?)payload["thread"]!["file"], (int?)payload["thread"]!["startLine"], (int?)payload["thread"]!["endLine"],
                    (string?)payload["thread"]!["side"], (string?)payload["thread"]!["commit"]),
                Is.EqualTo(("src/Loop.cs", (int?)3, (int?)4, "new", head)));
            Assert.That(payload["comments"]!.AsArray().Select(comment => ((string?)comment!["author"], (string?)comment["text"])),
                Is.EqualTo(new[] { ("owner", Ask), ("session", Reply) }));
            Assert.That(sent, Is.Zero, "the mirrored comments are not handed to the session as new host comments");
            Assert.That(echoed, Is.EqualTo(new[] { ReviewDelivery.MirroredFromBoard, ReviewDelivery.MirroredFromBoard }));
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
            Assert.That(Session.Received(SessionId).Count(line => (string?)line["kind"] == "hook-context"), Is.EqualTo(1), "delivered exactly once");
        });
    }

    [Test]
    public async Task Thread_ReachesAnIdleSessionWithItsNextPromptOnceAndIsThenSeen()
    {
        Session.WriteScenario(Scenario("""{"type":"turn","tools":[]}""", """{"type":"turn","tools":[]}""", """{"type":"turn","tools":[]}"""));
        await LaunchAsync();
        await StopAsync(1);

        DiffThreadViewModel thread = await CommentAsync();
        await _window.OpenInSessionAsync(thread);
        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        bool interrupted = Session.Received(SessionId).Any(line => (string?)line["kind"] == "hook-context");

        Session.SendPrompt(SessionId, "Carry on.");
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the thread as hook context", line => (string?)line["kind"] == "hook-context");
        await StopAsync(2);
        await _window.RefreshThreadsAsync(CancellationToken.None);
        string handed = thread.State;

        await _board.PumpUntilSeenAsync(SessionId, message);
        await _window.RefreshThreadsAsync(CancellationToken.None);
        Session.SendPrompt(SessionId, "One more turn.");
        await StopAsync(3);

        Assert.Multiple(() =>
        {
            Assert.That(interrupted, Is.False, "an idle session is not interrupted for a review thread");
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Does.StartWith($"[board:{message.Id}] Review thread B1 by the owner on src/Loop.cs lines 3-4 in sample-repo at commit ")
                .And.Contain($": {Ask}\n   3 +gamma\n   4 +delta"));
            Assert.That(handed, Is.EqualTo("open, handed to the session").Or.EqualTo("open, seen by the session"));
            Assert.That(thread.State, Is.EqualTo("open, seen by the session"));
            Assert.That(Session.Received(SessionId).Count(line => (string?)line["kind"] == "hook-context"), Is.EqualTo(1), "delivered exactly once");
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });
    }

    private static CardWatch Watch() => new(StandInBoard.Card, Branch, [new WatchedRepo(Pr.Repo, "https://example.test/sample-org/sample-repo")], []);

    private static string Scenario(params string[] steps) => $$"""{"steps":[{{string.Join(",", steps)}}]}""";

    /// <summary>The owner's side, through what the window's buttons call: read the changes, pick two lines, save a comment.</summary>
    private async Task<DiffThreadViewModel> CommentAsync()
    {
        await _window.LoadAsync(CancellationToken.None);
        Assert.That(_window.Files.Select(file => file.Path), Is.EqualTo(new[] { "src/Loop.cs" }), _window.Status);

        _window.Selection = [.. _window.Rows.OfType<DiffLineRow>().Where(row => row.Line.NewLine is 3 or 4)];
        _window.CommentCommand.Execute(null);
        DiffCommentBoxRow box = _window.Rows.OfType<DiffCommentBoxRow>().Single();
        box.Text = Ask;

        Assert.That(await _window.SaveCommentAsync(box, CancellationToken.None), Is.Not.Null, _window.Status);

        return _window.Threads.Single();
    }

    private ReviewCardView? HostView() =>
        _hostReview.ViewsAsync([StandInBoard.Card], _ => ReviewQueue.None, CancellationToken.None).GetAwaiter().GetResult().Single();

    private async Task LaunchAsync()
    {
        LaunchSpec spec = _board.Compose(SessionId, "Begin the work.") with
        {
            McpConfig = TheseusMcp.ConfigJson(_server.Port, SessionId),
            AllowedTools = TheseusMcp.AllowedToolsFor(_tools.Select(tool => tool.Name)),
        };

        StandInLaunch launch = _board.Start(spec);
        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
    }

    // The registry says idle before the first turn has run, so the end of a turn is read from its Stop hook first.
    private async Task StopAsync(int count)
    {
        await Session.WaitForHookAsync(SessionId, $"Stop hook number {count}",
            line => (string?)line["event"] == "Stop" && Session.HookRuns(SessionId).Count(run => (string?)run["event"] == "Stop") >= count);
        await Session.WaitForStatusAsync(SessionId, "idle");
    }

    private JsonObject ToolResult(string tool, int index)
    {
        JsonObject line = Session.Received(SessionId)
            .Where(received => (string?)received["kind"] == "tool-server-result" && (string?)received["tool"] == tool)
            .ElementAt(index);
        JsonObject result = line["result"]!.AsObject();

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();
    }

    /// <summary>What the review feature's refresh does: the watch list, the board's threads read, the transcripts read up to now, then delivery.</summary>
    private async Task<int> JudgeAsync()
    {
        await _hostReview.UpdateWatchersAsync([Watch()], await _feed.RecordsAsync(CancellationToken.None), [StandInBoard.Card], CancellationToken.None);
        await _service.ThreadsAsync(StandInBoard.Card, CancellationToken.None);
        await _transcripts.PumpAsync(CancellationToken.None);

        return await _hostReview.DeliverAsync(CancellationToken.None);
    }

    private async Task PlayAsync(params string[] lines)
    {
        string marker = $"Played batch {++_played}.";

        _source.Play([.. lines, Pr.Status("ok", marker)]);

        await ScriptedSource.UntilAsync($"the source to have played batch {_played}", () => _host.Statuses[0].Message == marker);

        Assert.That(_host.Statuses[0].SkippedLines, Is.Zero);
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }
}
