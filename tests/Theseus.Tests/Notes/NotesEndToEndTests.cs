using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Features.Delivery;
using Theseus.App.Services;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;
using Theseus.Tests.StandIn;
using static Theseus.Tests.Notes.NoteFixtures;

namespace Theseus.Tests.Notes;

/// <summary>
/// Two cards, each with a stand-in session, passing a note through the real tool server, mailbox,
/// shipped hook and transcript follower. Sessions are started only through the stand-in board, which
/// runs them without a window.
/// </summary>
[TestFixture]
[NonParallelizable]
public class NotesEndToEndTests
{
    private const string CardA = "card-a";
    private const string CardB = "card-b";
    private const string SessionA = "a1a1a1a1-1111-4222-8333-444455556666";
    private const string SessionB = "b2b2b2b2-1111-4222-8333-444455556666";
    private const string NoteText = "The schema moved to version two.";

    private const string HeldTool = """{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""";
    private const string NoTools = """{"steps":[{"type":"turn","tools":[]}]}""";

    private static readonly string SendAndRead = $$$"""
        {"steps":[
          {"type":"call-tool-server","name":"send_note","arguments":{"to":"{{{CardB}}}","text":"{{{NoteText}}}"}},
          {"type":"call-tool-server","name":"read_notes","arguments":{}}
        ]}
        """;

    private StandInBoard _board = null!;
    private McpHttpServer _server = null!;
    private McpHandler _handler = null!;
    private CardLog _log = null!;
    private TranscriptPumpParticipant _pump = null!;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();
        _board.Kinds.Register(NoteMessages.Info);
        _log = new CardLog(_board.Paths.CardsRoot);

        BoardCardDirectory directory = new(
            () => [Workstream(CardA, "Card A", SessionA), Workstream(CardB, "Card B", SessionB)],
            () => Session.ReadRegistry().Live);
        NoteSender sender = new(_board.Mailbox, _board.Kinds, _log, _board.Paths.CardsRoot, () => DateTimeOffset.UtcNow);

        _handler = new McpHandler(
            NoteTools.Create(directory, sender, new NoteHistory(_log, _board.Mailbox), new RecordingRefresh()),
            sessionId => sessionId switch
            {
                SessionA => new McpSession(SessionA, CardA, "Card A"),
                SessionB => new McpSession(SessionB, CardB, "Card B"),
                _ => null,
            });
        _server = new McpHttpServer(_handler, FreePort());
        Assert.That(_server.Start(), Is.True, "the tool server could not listen on localhost");

        TranscriptFollower follower = new(_board.Paths, Path.Combine(Session.Root, "notes-offsets.json"));
        follower.Subscribe(new DeliveryConfirmation(_board.Mailbox, () => DateTimeOffset.UtcNow));
        _pump = new TranscriptPumpParticipant(follower);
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
    public async Task Note_FromOneSessionReachesAWorkingSessionMidTurnOnceAndIsSeenFromTheSender()
    {
        await LaunchAsync(CardB, SessionB, HeldTool);
        await Session.WaitForHookAsync(SessionB, "the opening prompt's hook", line => (string?)line["event"] == HookEvents.UserPromptSubmit);
        await Session.WaitForStatusAsync(SessionB, "busy");

        await LaunchAsync(CardA, SessionA, SendAndRead);
        string messageId = (string)(await ToolResultAsync(SessionA, 1))["messageId"]!;

        Session.SendRelease(SessionB);
        JsonObject context = await Session.WaitForReceivedAsync(SessionB, "the note as hook context", line => (string?)line["kind"] == "hook-context");
        await TurnEndedAsync(SessionB);

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)context["text"], Is.EqualTo($"[board:{messageId}] Note from card \"Card A\" (card-a): {NoteText}"));
            Assert.That(Deliveries(SessionB, messageId), Is.EqualTo(1));
        });

        await PumpUntilSeenAsync(SessionB, messageId);
        Session.SendPrompt(SessionA, "Read your notes.");
        JsonObject read = await ToolResultAsync(SessionA, 2);
        JsonObject note = read["notes"]!.AsArray().OfType<JsonObject>().Single();

        List<CardLogEntry> onA = await ReadLogAsync(CardA);
        List<CardLogEntry> onB = await ReadLogAsync(CardB);

        Assert.Multiple(() =>
        {
            Assert.That(((string?)note["messageId"], (string?)note["direction"], (string?)note["to"], (string?)note["state"]),
                Is.EqualTo((messageId, "sent", CardB, "seen")));
            Assert.That(onA.Select(entry => (entry.Kind, entry.RelatedCardKey, entry.Reference, entry.Text)),
                Is.EqualTo(new[] { ("note.sent", (string?)CardB, (string?)messageId, NoteText) }));
            Assert.That(onB.Select(entry => (entry.Kind, entry.RelatedCardKey, entry.Reference, entry.Text)),
                Is.EqualTo(new[] { ("note.received", (string?)CardA, (string?)messageId, NoteText) }));
            Assert.That(Deliveries(SessionB, messageId), Is.EqualTo(1), "handed over exactly once");
        });
    }

    [Test]
    public async Task Note_ForAnIdleSessionArrivesWithItsNextPrompt()
    {
        await LaunchAsync(CardB, SessionB, NoTools);
        await TurnEndedAsync(SessionB);

        await LaunchAsync(CardA, SessionA, SendAndRead);
        string messageId = (string)(await ToolResultAsync(SessionA, 1))["messageId"]!;

        Session.SendPrompt(SessionB, "Carry on.");
        JsonObject context = await Session.WaitForReceivedAsync(SessionB, "the note as hook context", line => (string?)line["kind"] == "hook-context");
        await TurnEndedAsync(SessionB, stops: 2);

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Does.StartWith($"[board:{messageId}] Note from card \"Card A\" (card-a): "));
            Assert.That(Deliveries(SessionB, messageId), Is.EqualTo(1));
        });

        Assert.That((await PumpUntilSeenAsync(SessionB, messageId)).SeenUtc, Is.Not.Null);
    }

    [Test]
    public async Task Note_ForACardWithNoLiveSessionWaitsAndArrivesWhenASessionStarts()
    {
        await LaunchAsync(CardA, SessionA, SendAndRead);
        string messageId = (string)(await ToolResultAsync(SessionA, 1))["messageId"]!;

        Assert.That(_board.Mailbox.Pending(CardB).Select(message => message.Id), Is.EqualTo(new[] { messageId }));

        await LaunchAsync(CardB, SessionB, NoTools);
        JsonObject context = await Session.WaitForReceivedAsync(SessionB, "the note as hook context", line => (string?)line["kind"] == "hook-context");
        await TurnEndedAsync(SessionB);

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.SessionStart));
            Assert.That((string?)context["text"], Does.StartWith($"[board:{messageId}] "));
            Assert.That(Deliveries(SessionB, messageId), Is.EqualTo(1));
            Assert.That(_board.Mailbox.Pending(CardB), Is.Empty);
        });
    }

    private async Task LaunchAsync(string cardKey, string sessionId, string scenario)
    {
        string scenarioPath = Path.Combine(Session.Root, $"scenario-{sessionId}.json");
        File.WriteAllText(scenarioPath, scenario);

        LaunchSpec drafted = new(sessionId, LaunchMode.FirstRun, StandInSession.Executable, Session.WorkingDirectory, cardKey,
            "Begin the work.", []);
        LaunchSpec spec = _board.Composer.Compose(new LaunchDraft(drafted, cardKey, StandInBoard.NewLaunchId()),
            [new StandInVariables(Session.ClaudeHome, scenarioPath)]) with
        {
            McpConfig = TheseusMcp.ConfigJson(_server.Port, sessionId),
            AllowedTools = TheseusMcp.AllowedToolsFor(_handler.ToolNames),
        };

        StandInLaunch launch = _board.Start(spec);
        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
    }

    /// <summary>The parsed text of the session's nth tool server result, counting from one.</summary>
    private async Task<JsonObject> ToolResultAsync(string sessionId, int nth)
    {
        await Session.WaitForAsync($"tool server result {nth} of {sessionId}", () =>
            Session.Received(sessionId).Count(line => (string?)line["kind"] == "tool-server-result") >= nth ? new object() : null);

        JsonObject line = Session.Received(sessionId).Where(received => (string?)received["kind"] == "tool-server-result").ElementAt(nth - 1);
        JsonNode result = line["result"]!;

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
    }

    private int Deliveries(string sessionId, string messageId) =>
        Session.Received(sessionId).Count(line => (string?)line["kind"] == "hook-context"
                                                  && ((string?)line["text"] ?? string.Empty).Contains($"[board:{messageId}]", StringComparison.Ordinal));

    /// <summary>
    /// The registry says idle from the moment a session registers, before its first turn has run, so
    /// the end of a turn is read from the Stop hook having run.
    /// </summary>
    private async Task TurnEndedAsync(string sessionId, int stops = 1)
    {
        await Session.WaitForAsync($"{stops} turn end(s) of {sessionId}", () =>
            Session.HookRuns(sessionId).Count(line => (string?)line["event"] == HookEvents.Stop) >= stops ? new object() : null);
        await Session.WaitForStatusAsync(sessionId, "idle");
    }

    private Task<DeliveryReceipt> PumpUntilSeenAsync(string sessionId, string messageId) =>
        Session.WaitForAsync($"note {messageId} to be confirmed as seen in the transcript of {sessionId}", () =>
        {
            BoardSnapshot snapshot = new(
                [Workstream(CardA, "Card A", SessionA), Workstream(CardB, "Card B", SessionB)], [], DateTimeOffset.UtcNow);

            _pump.GatherAsync(snapshot, CancellationToken.None).GetAwaiter().GetResult()(new IgnoringSurface());

            return _board.Mailbox.Delivered(CardB).FirstOrDefault(receipt => receipt.Message.Id == messageId) is { SeenUtc: not null } seen
                ? seen
                : null;
        });

    private async Task<List<CardLogEntry>> ReadLogAsync(string cardKey)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(cardKey, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    /// <summary>What the stand-in needs to find its home and this launch's own scenario.</summary>
    private sealed class StandInVariables(string claudeHome, string scenarioPath) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft)
        {
            draft.Environment["THESEUS_CLAUDE_HOME"] = claudeHome;
            draft.Environment["THESEUS_STANDIN_SCENARIO"] = scenarioPath;
        }
    }

    private sealed class IgnoringSurface : IBoardSurface
    {
        public void SetFacet(string cardKey, CardFacet facet)
        {
        }

        public void ClearFacet(string cardKey, string slot)
        {
        }

        public void Notice(string text) => Assert.Fail($"a transcript observer failed: {text}");
    }
}
