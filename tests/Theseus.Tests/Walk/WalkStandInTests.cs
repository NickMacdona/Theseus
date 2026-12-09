using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Walk;
using Theseus.Tests.Pack;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Walk;

/// <summary>
/// A card with a live stand-in session is moved into the walk test pack's stage and out again: the
/// stage's lock follows the card, the shipped hook's guard lets the holding card's command through,
/// the session records cases through the real tool server, and the lock passes to the waiting card.
/// </summary>
[TestFixture]
[NonParallelizable]
public class WalkStandInTests
{
    private const string SessionA = "3c3c3c3c-1111-4222-8333-444455556666";
    private const string Matching = "sample-stack-up --seed";

    private static readonly LockCard CardA = new(StandInBoard.Card, "Sample card");
    private static readonly LockCard CardB = new("card-b", "Card B");
    private static readonly IReadOnlyList<string> Lanes = ["Doing", "Walk", "Done"];

    private StandInBoard _board = null!;
    private LockService _locks = null!;
    private WalkService _walk = null!;
    private McpHttpServer _server = null!;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        _board = new StandInBoard();

        foreach (MessageKindInfo kind in LockMessages.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        _board.Kinds.Register(WalkService.Kind);

        PackBinding.Loaded pack = (PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("walk"));
        LockStore store = new(LockPaths.In(_board.Paths.DataDirectory), pack.Manifest.Locks);
        store.PrepareAsync(CancellationToken.None).GetAwaiter().GetResult();
        CardLog log = new(_board.Paths.CardsRoot);
        _locks = new LockService(store, log, _board.Mailbox, _board.Kinds, new SystemClock(), TimeZoneInfo.Local);
        _walk = new WalkService(new PackStages(pack), _locks, new CardDataStore(_board.Paths.CardsRoot), log, _board.Mailbox, _board.Kinds,
            new SystemClock());

        McpHandler handler = new(WalkTools.Create(_walk),
            sessionId => string.Equals(sessionId, SessionA, StringComparison.OrdinalIgnoreCase) ? new McpSession(SessionA, CardA.Key, CardA.Title) : null);
        _server = new McpHttpServer(handler, FreePort());
        Assert.That(_server.Start(), Is.True, "the tool server could not listen on localhost");
    }

    [TearDown]
    public async Task TearDown()
    {
        _board?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    [Test]
    public async Task StageLock_FollowsTheCardInAndOutAndTheSessionRecordsItsCases()
    {
        Session.WriteScenario($$$"""
            {"steps":[
              {"type":"turn","tools":[]},
              {"type":"turn","tools":[{"name":"Bash","input":{"command":"{{{Matching}}}"}}]},
              {"type":"call-tool-server","name":"record_case","arguments":{"name":"sign in","result":"passed"}},
              {"type":"call-tool-server","name":"record_case","arguments":{"name":"search","result":"failed","note":"no results"}},
              {"type":"call-tool-server","name":"record_case","arguments":{"name":"search","result":"passed"}},
              {"type":"call-tool-server","name":"list_cases","arguments":{}}
            ]}
            """);
        await LaunchAsync();
        await StopAsync(1);

        await ObserveAsync(("Doing", "Doing"));
        await ObserveAsync(("Walk", "Doing"));
        await ObserveAsync(("Walk", "Walk"));

        LockState walking = await StateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(walking.IsHeldBy(CardA.Key), Is.True);
            Assert.That(walking.PositionOf(CardB.Key), Is.EqualTo(1));
        });

        Session.SendPrompt(SessionA, "Walk the cases.");
        await StopAsync(2);

        SessionMessage entered = Delivered().Single();
        Assert.Multiple(() =>
        {
            Assert.That(entered.Text, Is.EqualTo("Stage Walk holds locks: sample-stack is now held by this card."));
            Assert.That(Contexts(), Does.Contain($"[board:{entered.Id}] {entered.Text}"));
            Assert.That(Session.Received(SessionA).Where(line => (string?)line["kind"] == "tool-denied"), Is.Empty,
                "the guard lets the holding card's matching command run");
            Assert.That(Session.HookRuns(SessionA).Count(run => (string?)run["event"] == "PreToolUse"
                                                                && ((string?)run["command"] ?? string.Empty).EndsWith(" guard", StringComparison.Ordinal)),
                Is.EqualTo(1), "the guard ran for the matching command");
        });

        foreach (string prompt in new[] { "Sign in.", "Search.", "Search again.", "List them." })
        {
            Session.SendPrompt(SessionA, prompt);
        }

        await StopAsync(6);

        JsonObject failed = ToolResult("record_case", 1);
        JsonObject passedAgain = ToolResult("record_case", 2);
        JsonObject listed = ToolResult("list_cases", 0);
        Assert.Multiple(() =>
        {
            Assert.That((string?)failed["case"]!["result"], Is.EqualTo("failed"));
            Assert.That((string?)failed["pass"]!["summary"], Is.EqualTo("2 cases: 1 passed, 1 failed."));
            Assert.That((string?)passedAgain["case"]!["result"], Is.EqualTo("passed"));
            Assert.That(((JsonArray)passedAgain["case"]!["earlier"]!).Select(item => (string?)item!["result"]), Is.EqualTo(new[] { "failed" }));
            Assert.That((string?)listed["summary"], Is.EqualTo("2 cases: 2 passed."));
            Assert.That(((JsonArray)listed["cases"]!).Select(item => (string?)item!["name"]), Is.EqualTo(new[] { "sign in", "search" }));
        });

        await ObserveAsync(("Done", "Walk"));

        LockState after = await StateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(after.IsHeldBy(CardB.Key), Is.True, "the waiting card gets the lock");
            Assert.That(_board.Mailbox.Pending(CardB.Key).Select(message => message.Kind), Does.Contain(LockMessages.GrantedKind));
        });

        Session.SendPrompt(SessionA, "Carry on.");
        await StopAsync(7);

        SessionMessage left = Delivered().Single(message => message.Id != entered.Id);
        Assert.Multiple(() =>
        {
            Assert.That(left.Text, Is.EqualTo("Left stage Walk: lock sample-stack released."));
            Assert.That(Contexts(), Does.Contain($"[board:{left.Id}] {left.Text}"));
        });
    }

    private async Task LaunchAsync()
    {
        LaunchSpec spec = _board.Compose(SessionA, "Begin.",
            contributors: [new LockGuardContributor(() => StandInSession.HookExecutable, LocksSettings.DefaultShellToolMatcher)]) with
        {
            McpConfig = TheseusMcp.ConfigJson(_server.Port, SessionA),
            AllowedTools = TheseusMcp.AllowedToolsFor([WalkTools.Record, WalkTools.List]),
        };

        StandInLaunch launch = _board.Start(spec);
        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
    }

    private Task ObserveAsync((string A, string B) lanes) => _walk.ObserveAsync(
        [Card(CardA, lanes.A, SessionA), Card(CardB, lanes.B, null)], Lanes, CancellationToken.None);

    private static Workstream Card(LockCard card, string lane, string? sessionId) =>
        new(card.Key, card.Title, "#208DD7", false, @"C:\work", [], "Carry on.", 0, lane, false, false, false, sessionId, [], null,
            DateTimeOffset.UtcNow);

    private async Task<LockState> StateAsync() =>
        (await _locks.ListAsync(CancellationToken.None)).Single(state => state.Name == "sample-stack");

    private IReadOnlyList<SessionMessage> Delivered() =>
        [.. _board.Mailbox.Delivered(CardA.Key).Select(receipt => receipt.Message).Where(message => message.Kind == WalkService.Kind.Kind)];

    private IReadOnlyList<string?> Contexts() =>
        [.. Session.Received(SessionA).Where(line => (string?)line["kind"] == "hook-context").Select(line => (string?)line["text"])];

    /// <summary>The registry says idle before the first turn has run, so the end of a turn is read from its Stop hook.</summary>
    private async Task StopAsync(int count)
    {
        await Session.WaitForHookAsync(SessionA, $"Stop hook number {count}",
            line => (string?)line["event"] == "Stop"
                    && Session.HookRuns(SessionA).Count(run => (string?)run["event"] == "Stop") >= count);
        await Session.WaitForStatusAsync(SessionA, "idle");
    }

    private JsonObject ToolResult(string tool, int index)
    {
        JsonObject line = Session.Received(SessionA)
            .Where(received => (string?)received["kind"] == "tool-server-result" && (string?)received["tool"] == tool)
            .ElementAt(index);

        Assert.That((bool)line["result"]!["isError"]!, Is.False, line.ToJsonString());

        return (JsonObject)JsonNode.Parse((string)line["result"]!["content"]![0]!["text"]!)!;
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
