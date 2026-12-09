using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Launching;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Pack;
using Theseus.Tests.Events;
using Theseus.Tests.Notes;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Links;

/// <summary>
/// A blocked card's live stand-in session marks itself blocked through the real tool server, a real
/// event source process reports the blocker merged, and the session is handed the news through the
/// real feed, book, mailbox and shipped hook. The source and the session are started with no window.
/// An idle session is woken only by a keystroke into its tab, which cannot be sent unattended, so
/// the news is read on the session's next prompt.
/// </summary>
[TestFixture]
[NonParallelizable]
[CancelAfter(180_000)]
public class LinksEndToEndTests
{
    private const string CardW = "card-w";
    private const string CardB = "card-b";
    private const string SessionW = "c3c3c3c3-1111-4222-8333-444455556666";

    private StandInBoard _board = null!;
    private ScriptedSource _source = null!;
    private PullRequestFeed _feed = null!;
    private EventSourceHost _host = null!;
    private WatchBook _watches = null!;
    private CardWatchList _watchList = null!;
    private LinkBook _book = null!;
    private CardLog _log = null!;
    private McpHttpServer _server = null!;
    private McpHandler _handler = null!;
    private int _played;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();
        _source = new ScriptedSource();
        _played = 0;

        foreach (MessageKindInfo kind in LinkBook.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        ISystemClock clock = new SystemClock();
        CardDataStore data = new(_board.Paths.CardsRoot);

        _log = new CardLog(_board.Paths.CardsRoot);
        CardWatchStore watchStore = new(data);

        _watches = new WatchBook(watchStore);
        _watchList = new CardWatchList(watchStore, _watches, new WatchListBuilder(_ => [], data, watchStore));
        _feed = new PullRequestFeed(new PullRequestLedgerFile(PullRequestLedgerFile.PathIn(_board.Paths)), clock);
        _book = new LinkBook(data, _log, _board.Mailbox, _board.Kinds, clock, _watchList, _feed);
        _feed.Subscribe(_book.OnFactAsync);
        _host = new EventSourceHost([_source.Source("scripted")], new PackProcessRunner(), _source.Options,
            () => _watches.WatchLine, _feed.AcceptAsync, clock);
        _watches.Changed += _host.WatchChanged;

        BoardCardDirectory directory = new(
            () => [NoteFixtures.Workstream(CardW, "Waiting work", SessionW), NoteFixtures.Workstream(CardB, "Blocking work")],
            () => Session.ReadRegistry().Live);

        _handler = new McpHandler(
            LinkTools.Create(_book, directory, new NoteFixtures.RecordingRefresh(), () => DateTimeOffset.UtcNow),
            sessionId => sessionId == SessionW ? new McpSession(SessionW, CardW, "Waiting work") : null);
        _server = new McpHttpServer(_handler, FreePort());
        Assert.That(_server.Start(), Is.True, "the tool server could not listen on localhost");
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        _feed?.Dispose();
        _watchList?.Dispose();
        _source?.Dispose();
        _board?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    [Test]
    public async Task PullRequestLink_ClearsOnTheMergeAndTheIdleSessionIsHandedTheFactOnceWithItsNextPrompt()
    {
        _watches.Replace([new CardWatchInputs(CardB, null, [], [Pr.Url])]);
        _host.Start();
        await PlayAsync(Pr.Line(Pr.State()));

        await LaunchAsync(BlockOn(Pr.Url));
        JsonObject made = await ToolResultAsync();
        string id = (string)made["link"]!["id"]!;
        await FirstTurnEndedAsync();

        await PlayAsync(Pr.Line(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1)));
        await PlayAsync(Pr.Line(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 2)));
        SessionMessage message = _board.Mailbox.Pending(CardW).Single();

        Session.SendPrompt(SessionW, "Carry on.");
        JsonObject context = await Session.WaitForReceivedAsync(SessionW, "the fact as hook context", line => (string?)line["kind"] == "hook-context");

        const string fact =
            "Blocker cleared: pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4. This card has no open blockers.";

        Assert.Multiple(() =>
        {
            Assert.That((string?)made["link"]!["state"], Is.EqualTo("open"));
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Is.EqualTo($"[board:{message.Id}] {fact}"), "the token comes first");
            Assert.That(Deliveries(message.Id), Is.EqualTo(1));
            Assert.That(_board.Mailbox.Pending(CardW), Is.Empty);
        });

        BlockLink link = await LinkAsync(id);
        Assert.That((link.State, link.Closure!.PullRequest), Is.EqualTo((LinkState.Cleared, Pr.Url)));
        Assert.That(await KindsAsync(CardW), Is.EqualTo(new[] { LinkBook.LogLinked, LinkBook.LogCleared }));
        Assert.That(await KindsAsync(CardB), Is.EqualTo(new[] { LinkBook.LogLinked, LinkBook.LogCleared }));
    }

    [Test]
    public async Task PullRequestLink_HasTheBlockedCardWatchAPullRequestNoCardWatchedUntilItsMergeClearsTheLink()
    {
        _host.Start();

        await LaunchAsync(BlockOn(Pr.Url));
        JsonObject made = await ToolResultAsync();
        string id = (string)made["link"]!["id"]!;
        await FirstTurnEndedAsync();

        string watching = await ScriptedSource.EventuallyAsync("the source to be told the blocked card watches the pull request",
            () => _source.WatchLines().LastOrDefault(line => line.Contains(Pr.Url, StringComparison.Ordinal)));
        await PlayAsync(Pr.Line(Pr.State()));
        LinkState whileActive = (await LinkAsync(id)).State;

        await PlayAsync(Pr.Line(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1)));
        SessionMessage message = _board.Mailbox.Pending(CardW).Single();
        await ScriptedSource.UntilAsync("the source to be told the pull request is no longer watched",
            () => !_source.WatchLines()[^1].Contains(Pr.Url, StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That((string?)made["link"]!["watching"],
                Is.EqualTo("This card watches the pull request because of this link, and stops when the link closes."));
            Assert.That(made["link"]!["unwatched"], Is.Null);
            Assert.That(watching, Does.Contain($"\"card\":\"{CardW}\""));
            Assert.That(whileActive, Is.EqualTo(LinkState.Open));
            Assert.That(message.Text, Does.StartWith("Blocker cleared: pull request 123"));
            Assert.That(_watches.Find(CardW), Is.Null, "the watch the link added goes with the link");
        });

        Assert.That((await LinkAsync(id)).State, Is.EqualTo(LinkState.Cleared));
    }

    [Test]
    public async Task CardLink_ClearsOnlyWhenTheSecondOfTheBlockingCardsPullRequestsMerges()
    {
        const string url124 = LinkFixture.Url124;

        _watches.Replace([new CardWatchInputs(CardB, null, [], [Pr.Url, url124])]);
        _host.Start();
        await PlayAsync(Pr.Line(Pr.State()), Pr.Line(LinkFixture.Second()));

        await LaunchAsync(BlockOn(CardB));
        string id = (string)(await ToolResultAsync())["link"]!["id"]!;
        await FirstTurnEndedAsync();

        await PlayAsync(Pr.Line(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1)));
        LinkState afterFirst = (await LinkAsync(id)).State;
        int waitingAfterFirst = _board.Mailbox.Pending(CardW).Count;

        await PlayAsync(Pr.Line(LinkFixture.Second(PullRequestStatus.Merged, minute: 2)));
        SessionMessage message = _board.Mailbox.Pending(CardW).Single();

        Session.SendPrompt(SessionW, "Carry on.");
        JsonObject context = await Session.WaitForReceivedAsync(SessionW, "the fact as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.Multiple(() =>
        {
            Assert.That(afterFirst, Is.EqualTo(LinkState.Open));
            Assert.That(waitingAfterFirst, Is.Zero);
            Assert.That((string?)context["text"], Is.EqualTo(
                $"[board:{message.Id}] Blocker cleared: every pull request watched by card \"Blocking work\" (card-b) has merged (the last was "
                + "pull request 124 \"Add the other thing\" in repo sample-repo, merged into main as 9f8e7d6). This card has no open blockers."));
            Assert.That(Deliveries(message.Id), Is.EqualTo(1));
        });

        Assert.That((await LinkAsync(id)).State, Is.EqualTo(LinkState.Cleared));
        Assert.That(await KindsAsync(CardB), Is.EqualTo(new[] { LinkBook.LogLinked, LinkBook.LogCleared }));
    }

    private static string BlockOn(string blocker) =>
        new JsonObject
        {
            ["steps"] = new JsonArray(new JsonObject
            {
                ["type"] = "call-tool-server",
                ["name"] = "block_on",
                ["arguments"] = new JsonObject { ["blocker"] = blocker },
            }),
        }.ToJsonString();

    private async Task LaunchAsync(string scenario)
    {
        string scenarioPath = Path.Combine(Session.Root, "scenario-links.json");
        File.WriteAllText(scenarioPath, scenario);

        LaunchSpec drafted = new(SessionW, LaunchMode.FirstRun, StandInSession.Executable, Session.WorkingDirectory, CardW,
            "Begin the work.", []);
        LaunchSpec spec = _board.Composer.Compose(new LaunchDraft(drafted, CardW, StandInBoard.NewLaunchId()),
            [new StandInVariables(Session.ClaudeHome, scenarioPath)]) with
        {
            McpConfig = TheseusMcp.ConfigJson(_server.Port, SessionW),
            AllowedTools = TheseusMcp.AllowedToolsFor(_handler.ToolNames),
        };

        StandInLaunch launch = _board.Start(spec);
        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
    }

    private async Task<JsonObject> ToolResultAsync()
    {
        JsonObject line = await Session.WaitForReceivedAsync(SessionW, "the block_on result", received => (string?)received["kind"] == "tool-server-result");
        JsonNode result = line["result"]!;

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();
    }

    /// <summary>The registry says idle from the moment a session registers, so the end of the first turn is read from its Stop hook.</summary>
    private async Task FirstTurnEndedAsync()
    {
        await Session.WaitForHookAsync(SessionW, "the end of the first turn", line => (string?)line["event"] == HookEvents.Stop);
        await Session.WaitForStatusAsync(SessionW, "idle");
    }

    /// <summary>Has the source play these lines and waits until every one of them has been through the feed.</summary>
    private async Task PlayAsync(params string[] lines)
    {
        string marker = $"Played batch {++_played}.";

        _source.Play([.. lines, Pr.Status("ok", marker)]);

        await ScriptedSource.UntilAsync($"the source to have played batch {_played}", () => _host.Statuses[0].Message == marker);

        Assert.That(_host.Statuses[0].SkippedLines, Is.Zero);
    }

    private int Deliveries(string messageId) =>
        Session.Received(SessionW).Count(line => (string?)line["kind"] == "hook-context"
                                                 && ((string?)line["text"] ?? string.Empty).Contains($"[board:{messageId}]", StringComparison.Ordinal));

    private async Task<BlockLink> LinkAsync(string id) =>
        (await _book.SnapshotAsync(CancellationToken.None)).Links.Single(view => view.Link.Id == id).Link;

    private async Task<List<string>> KindsAsync(string card)
    {
        List<string> kinds = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(card, CancellationToken.None))
        {
            kinds.Add(entry.Kind);
        }

        return kinds;
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    private sealed class StandInVariables(string claudeHome, string scenarioPath) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft)
        {
            draft.Environment["THESEUS_CLAUDE_HOME"] = claudeHome;
            draft.Environment["THESEUS_STANDIN_SCENARIO"] = scenarioPath;
        }
    }
}
