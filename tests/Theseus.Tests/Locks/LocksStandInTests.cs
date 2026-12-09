using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Launching;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Tests.Pack;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Locks;

/// <summary>
/// Two cards with live stand-in sessions share the test pack's lock: claims go through the real tool
/// server, and the shipped hook in guard mode refuses the matching command to the card not holding it.
/// </summary>
[TestFixture]
[NonParallelizable]
public class LocksStandInTests
{
    private const string SessionA = "1a1a1a1a-1111-4222-8333-444455556666";
    private const string SessionB = "2b2b2b2b-1111-4222-8333-444455556666";
    private const string Matching = "sample-stack-reset --seed";
    private const string Harmless = "echo hello";

    private static readonly LockCard CardA = new("card-a", "Card A");
    private static readonly LockCard CardB = new("card-b", "Card B");

    private StandInBoard _board = null!;
    private LockService _locks = null!;
    private McpHttpServer _server = null!;

    internal StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        _board = new StandInBoard();

        foreach (MessageKindInfo kind in LockMessages.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        PackBinding.Loaded pack = (PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("locks"));
        LockStore store = new(LockPaths.In(_board.Paths.DataDirectory), pack.Manifest.Locks);
        store.PrepareAsync(CancellationToken.None).GetAwaiter().GetResult();
        _locks = new LockService(store, new CardLog(_board.Paths.CardsRoot), _board.Mailbox, _board.Kinds, new SystemClock(), TimeZoneInfo.Local);

        Dictionary<string, McpSession> sessions = new(StringComparer.OrdinalIgnoreCase)
        {
            [SessionA] = new McpSession(SessionA, CardA.Key, CardA.Title),
            [SessionB] = new McpSession(SessionB, CardB.Key, CardB.Title),
        };

        McpHandler handler = new(LockTools.Create(_locks, new SystemClock(), TimeZoneInfo.Local),
            sessionId => sessions.TryGetValue(sessionId, out McpSession? session) ? session : null);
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
    public async Task Guard_LetsOnlyTheHoldingCardRunAMatchingCommandAndTheLockPassesToTheWaitingCard()
    {
        await LaunchAsync(CardA, SessionA, $$$"""
            {"steps":[
              {"type":"call-tool-server","name":"claim_lock","arguments":{"name":"sample-stack"}},
              {"type":"turn","tools":[{"name":"Bash","input":{"command":"{{{Matching}}}"}}]},
              {"type":"call-tool-server","name":"release_lock","arguments":{"name":"sample-stack"}}
            ]}
            """);
        await StopAsync(SessionA, 1);

        Assert.That(ToolResult(SessionA, "claim_lock", 0), Is.EqualTo("Lock sample-stack is now held by this card."));

        await LaunchAsync(CardB, SessionB, $$$"""
            {"steps":[
              {"type":"turn","tools":[
                {"name":"Bash","input":{"command":"{{{Matching}}}"}},
                {"name":"Bash","input":{"command":"{{{Harmless}}}"}}
              ]},
              {"type":"call-tool-server","name":"claim_lock","arguments":{"name":"sample-stack"}},
              {"type":"turn","tools":[{"name":"PowerShell","input":{"command":"{{{Matching}}}"}}]}
            ]}
            """);
        await StopAsync(SessionB, 1);

        Assert.That(Denials(SessionB), Has.Count.EqualTo(1), Session.Diagnostics());
        JsonObject denied = Denials(SessionB).Single();
        Assert.Multiple(() =>
        {
            Assert.That((string?)denied["tool"], Is.EqualTo("Bash"));
            Assert.That((string?)denied["reason"], Does.StartWith("Lock sample-stack is held by card \"Card A\" (card-a) since ")
                .And.EndWith("; this card does not hold it."));
            Assert.That(PreToolUseRuns(SessionB).Select(Command), Is.EqualTo(new[] { Matching, Harmless }),
                "the harmless command passed the guard too, and was not denied");
        });

        Session.SendPrompt(SessionB, "Claim it.");
        await StopAsync(SessionB, 2);

        Assert.That(ToolResult(SessionB, "claim_lock", 0), Does.EndWith("; this card is number 1 in the waiting list."));

        Session.SendPrompt(SessionA, "Use the stack.");
        await StopAsync(SessionA, 2);

        Assert.That(Denials(SessionA), Is.Empty, "the holding card's matching command runs");

        Session.SendPrompt(SessionA, "Release it.");
        await StopAsync(SessionA, 3);

        SessionMessage granted = _board.Mailbox.Pending(CardB.Key).Single();
        Assert.That((ToolResult(SessionA, "release_lock", 0), granted.Urgency), Is.EqualTo((
            "Lock sample-stack is released; it is now held by card \"Card B\" (card-b), the first in its waiting list.", MessageUrgency.Interrupt)));

        Session.SendPrompt(SessionB, "Carry on.");
        await StopAsync(SessionB, 3);

        Assert.Multiple(() =>
        {
            Assert.That(Session.Received(SessionB)
                    .Where(line => (string?)line["kind"] == "hook-context")
                    .Select(line => (string?)line["text"]),
                Has.Some.EqualTo($"[board:{granted.Id}] Lock sample-stack is now held by this card (released by card \"Card A\")."));
            Assert.That(Denials(SessionB), Has.Count.EqualTo(1), "once the lock is B's, B's matching command runs");
            Assert.That(PreToolUseRuns(SessionB).Select(Command).Last(), Is.EqualTo(Matching));
        });
    }

    [Test]
    public async Task DeletingTheHoldingCard_PassesItsLockToTheWaitingCardWhoseSessionIsToldAndMayThenRunTheCommand()
    {
        await _locks.ClaimAsync("sample-stack", CardA, null, CancellationToken.None);
        await LaunchAsync(CardB, SessionB, $$$"""
            {"steps":[
              {"type":"call-tool-server","name":"claim_lock","arguments":{"name":"sample-stack"}},
              {"type":"turn","tools":[{"name":"Bash","input":{"command":"{{{Matching}}}"}}]},
              {"type":"turn","tools":[{"name":"Bash","input":{"command":"{{{Matching}}}"}}]}
            ]}
            """);
        await StopAsync(SessionB, 1);
        Session.SendPrompt(SessionB, "Try the stack.");
        await StopAsync(SessionB, 2);
        int deniedWhileWaiting = Denials(SessionB).Count;

        IReadOnlyList<string> changes = await _locks.CardRemovedAsync(CardA.Key, CancellationToken.None);
        SessionMessage granted = _board.Mailbox.Pending(CardB.Key).Single();

        Session.SendPrompt(SessionB, "Try again.");
        await StopAsync(SessionB, 3);

        Assert.Multiple(() =>
        {
            Assert.That(ToolResult(SessionB, "claim_lock", 0), Does.EndWith("; this card is number 1 in the waiting list."));
            Assert.That(deniedWhileWaiting, Is.EqualTo(1));
            Assert.That(changes, Is.EqualTo(new[] { "released lock sample-stack, now held by card \"Card B\" (card-b)" }));
            Assert.That(Session.Received(SessionB)
                    .Where(line => (string?)line["kind"] == "hook-context")
                    .Select(line => (string?)line["text"]),
                Has.Some.EqualTo($"[board:{granted.Id}] Lock sample-stack is now held by this card (card \"Card A\", which held it, was deleted)."));
            Assert.That(Denials(SessionB), Has.Count.EqualTo(1), "once the deleted card's lock is B's, B's matching command runs");
        });
    }

    private async Task LaunchAsync(LockCard card, string sessionId, string scenario)
    {
        string scenarioPath = Path.Combine(Session.Root, $"{card.Key}.scenario.json");
        await File.WriteAllTextAsync(scenarioPath, scenario);

        LaunchSpec drafted = new(sessionId, LaunchMode.FirstRun, StandInSession.Executable, Session.WorkingDirectory, card.Title, "Begin.", []);
        LaunchSpec spec = _board.Composer.Compose(new LaunchDraft(drafted, card.Key, StandInBoard.NewLaunchId()),
        [
            new StandInHome(Session.ClaudeHome, scenarioPath),
            new LockGuardContributor(LocksSettings.DefaultShellToolMatcher),
        ]) with
        {
            McpConfig = TheseusMcp.ConfigJson(_server.Port, sessionId),
            AllowedTools = TheseusMcp.AllowedToolsFor([LockTools.Claim, LockTools.Release, LockTools.Status]),
        };

        StandInLaunch launch = _board.Start(spec);
        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
    }

    /// <summary>The registry says idle before the first turn has run, so the end of a turn is read from its Stop hook.</summary>
    private async Task StopAsync(string sessionId, int count)
    {
        await Session.WaitForHookAsync(sessionId, $"Stop hook number {count} of {sessionId}",
            line => (string?)line["event"] == "Stop"
                    && Session.HookRuns(sessionId).Count(run => (string?)run["event"] == "Stop") >= count);
        await Session.WaitForStatusAsync(sessionId, "idle");
    }

    private List<JsonObject> Denials(string sessionId) =>
        [.. Session.Received(sessionId).Where(line => (string?)line["kind"] == "tool-denied")];

    /// <summary>The guard's runs, one per shell tool call.</summary>
    private IEnumerable<JsonObject> PreToolUseRuns(string sessionId) =>
        Session.HookRuns(sessionId).Where(line => (string?)line["event"] == "PreToolUse"
                                                  && ((string?)line["command"] ?? string.Empty).EndsWith(" guard", StringComparison.Ordinal));

    private static string? Command(JsonObject run) => (string?)run["payload"]?["tool_input"]?["command"];

    private string ToolResult(string sessionId, string tool, int index)
    {
        JsonObject line = Session.Received(sessionId)
            .Where(received => (string?)received["kind"] == "tool-server-result" && (string?)received["tool"] == tool)
            .ElementAt(index);

        return (string)line["result"]!["content"]![0]!["text"]!;
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    private sealed class StandInHome(string claudeHome, string scenarioPath) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft)
        {
            draft.Environment["THESEUS_CLAUDE_HOME"] = claudeHome;
            draft.Environment["THESEUS_STANDIN_SCENARIO"] = scenarioPath;
        }
    }
}
