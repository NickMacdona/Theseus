using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Features.Inbox;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Inbox;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Refresh;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Inbox;

/// <summary>
/// A live stand-in session asks through the real tool server, goes idle, and gets the owner's answer
/// through the mailbox and the shipped hook with its next prompt.
/// </summary>
[TestFixture]
[NonParallelizable]
public class InboxStandInTests
{
    private const string SessionId = "9c9c9c9c-1111-4222-8333-444455556666";
    private const string Question = "Which port should the stack use?";

    private StandInBoard _board = null!;
    private InboxService _service = null!;
    private McpHttpServer _server = null!;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        _board = new StandInBoard();

        foreach (MessageKindInfo kind in InboxMessages.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        CardInbox inbox = new(new CardDataStore(_board.Paths.CardsRoot));
        _service = new InboxService(inbox, new CardLog(_board.Paths.CardsRoot), _board.Mailbox, _board.Kinds,
            new SystemClock(), _board.Paths.CardsRoot);

        McpHandler handler = new(InboxTools.Create(_service),
            sessionId => new McpSession(sessionId, StandInBoard.Card, "Sample card"));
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
    public async Task AskOwner_IsAnsweredOnTheBoardAndTheAnswerArrivesOnceWithTheNextPrompt()
    {
        Session.WriteScenario($$$"""
            {"steps":[
              {"type":"call-tool-server","name":"ask_owner","arguments":{"question":"{{{Question}}}","options":["8080","9090"]}},
              {"type":"call-tool-server","name":"ask_owner","arguments":{"question":"which port should  the stack use?"}},
              {"type":"call-tool-server","name":"inbox_status","arguments":{}}
            ]}
            """);

        await LaunchAsync();
        await StopAsync(1);

        JsonObject asked = ToolResult("ask_owner", 0);
        InboxItem item = (await _service.Inbox.ListOpenAsync(CancellationToken.None)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(((string?)asked["id"], (bool?)asked["matchedOpenItem"]), Is.EqualTo((item.Id, (bool?)false)));
            Assert.That((item.CardKey, item.SessionId, item.Text), Is.EqualTo((StandInBoard.Card, SessionId, Question)));
        });

        Session.SendPrompt(SessionId, "Ask it again.");
        await StopAsync(2);

        JsonObject again = ToolResult("ask_owner", 1);
        Assert.That(((string?)again["id"], (bool?)again["matchedOpenItem"], (int?)again["askedCount"]),
            Is.EqualTo((item.Id, (bool?)true, (int?)2)));

        InboxPanelViewModel panel = new(_service, new NoRefresh(), null);
        panel.Show(await _service.Inbox.ListOpenAsync(CancellationToken.None), key => key, DateTimeOffset.UtcNow);
        panel.Selected = panel.Items.Single();
        await panel.AnswerOptionCommand.ExecuteAsync("8080");

        SessionMessage answer = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Assert.That(panel.Failure, Is.Empty);
        Assert.That((answer.Kind, answer.Urgency), Is.EqualTo((InboxMessages.AnswerKind, MessageUrgency.Interrupt)));

        Session.SendPrompt(SessionId, "Carry on.");
        await StopAsync(3);

        JsonObject status = ToolResult("inbox_status", 0);
        JsonObject closed = status["recentlyClosed"]!.AsArray().Single()!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(Contexts(answer), Is.EqualTo(new[]
            {
                $"[board:{answer.Id}] Answer to inbox item {item.Id} (\"{Question}\"): 8080",
            }));
            Assert.That(_board.Receipt(answer)?.HookEvent, Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That(((string?)closed["id"], (string?)closed["state"], (string?)closed["answer"]),
                Is.EqualTo((item.Id, "answered", "8080")));
            Assert.That(status["open"]!.AsArray(), Is.Empty);
        });

        Session.SendPrompt(SessionId, "One more turn.");
        await StopAsync(4);

        Assert.That(Contexts(answer), Has.Length.EqualTo(1), "the answer is delivered exactly once");
        Assert.That((await _board.PumpUntilSeenAsync(SessionId, answer)).SeenUtc, Is.Not.Null);
    }

    [Test]
    public async Task HumanStep_MarkedDoneOnTheBoardArrivesWithTheNextPrompt()
    {
        Session.WriteScenario("""
            {"steps":[{"type":"call-tool-server","name":"human_step","arguments":{"description":"Log in to the package registry"}}]}
            """);

        await LaunchAsync();
        await StopAsync(1);

        string id = (string)ToolResult("human_step", 0)["id"]!;

        InboxPanelViewModel panel = new(_service, new NoRefresh(), null);
        panel.Show(await _service.Inbox.ListOpenAsync(CancellationToken.None), key => key, DateTimeOffset.UtcNow);
        panel.Selected = panel.Items.Single();
        panel.Note = "Logged in.";
        await panel.DoneCommand.ExecuteAsync(null);

        SessionMessage done = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Session.SendPrompt(SessionId, "Carry on.");
        await StopAsync(2);

        Assert.That(Contexts(done), Is.EqualTo(new[]
        {
            $"[board:{done.Id}] Inbox item {id} (\"Log in to the package registry\") is done. Note: Logged in.",
        }));
        Assert.That((await _service.Inbox.FindAsync(StandInBoard.Card, id, CancellationToken.None))!.State,
            Is.EqualTo(InboxItemState.Done));
    }

    private async Task LaunchAsync()
    {
        LaunchSpec spec = _board.Compose(SessionId, "Begin the work.") with
        {
            McpConfig = TheseusMcp.ConfigJson(_server.Port, SessionId),
            AllowedTools = TheseusMcp.AllowedToolsFor(InboxTools.Create(_service).Select(tool => tool.Name)),
        };

        StandInLaunch launch = _board.Start(spec);
        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
    }

    /// <summary>
    /// Waits for the session's nth Stop hook: the registry says idle before the first turn has run, so
    /// "the turn is over" is read from the hook having run, then from the status.
    /// </summary>
    private async Task StopAsync(int count)
    {
        await Session.WaitForHookAsync(SessionId, $"Stop hook number {count}",
            line => (string?)line["event"] == "Stop" && Stops() >= count);
        await Session.WaitForStatusAsync(SessionId, "idle");
    }

    private int Stops() => Session.HookRuns(SessionId).Count(line => (string?)line["event"] == "Stop");

    private JsonObject ToolResult(string tool, int index)
    {
        JsonObject line = Session.Received(SessionId)
            .Where(received => (string?)received["kind"] == "tool-server-result" && (string?)received["tool"] == tool)
            .ElementAt(index);
        JsonObject result = line["result"]!.AsObject();

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();
    }

    private string?[] Contexts(SessionMessage message) =>
    [
        .. Session.Received(SessionId)
            .Where(line => (string?)line["kind"] == "hook-context" && ((string?)line["text"] ?? string.Empty).Contains(message.Token))
            .Select(line => (string?)line["text"]),
    ];

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    private sealed class NoRefresh : IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }
}
