using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using static Theseus.Tests.Notes.NoteFixtures;

namespace Theseus.Tests.Notes;

/// <summary>The three tools over a real mailbox and card log in a temp folder, with the board's cards faked.</summary>
[TestFixture]
public class NoteToolsTests
{
    private const string SessionA = "aaaaaaaa-1111-4222-8333-444455556666";
    private const string SessionB = "bbbbbbbb-1111-4222-8333-444455556666";

    private static readonly McpSession CallerA = new(SessionA, "card-a", "Card A");

    private string _root = string.Empty;
    private FileSessionMailbox _mailbox = null!;
    private CardLog _log = null!;
    private RecordingRefresh _refresh = null!;
    private Dictionary<string, IMcpTool> _tools = null!;
    private List<Theseus.Core.Domain.Workstream> _workstreams = null!;
    private List<Theseus.Core.Sessions.LiveSession> _live = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-notetools-{Guid.NewGuid():N}");
        MessageKinds kinds = new();
        kinds.Register(NoteMessages.Info);
        _mailbox = new FileSessionMailbox(Path.Combine(_root, "mailbox"), kinds);
        _log = new CardLog(Path.Combine(_root, "cards"));
        _refresh = new RecordingRefresh();
        _workstreams =
        [
            Workstream("card-a", "Card A", SessionA),
            Workstream("card-b", "Card B", SessionB),
            Workstream("card-c", "Card C", "cccccccc-1111-4222-8333-444455556666"),
            Workstream("card-d", "Card D"),
            Workstream("card-old", "Old card", archived: true),
            Workstream("card-twin-1", "Twin"),
            Workstream("card-twin-2", "twin"),
        ];
        _live = [Live(SessionA, "busy"), Live(SessionB, "idle"), Live("cccccccc-1111-4222-8333-444455556666", "waiting")];

        BoardCardDirectory directory = new(() => _workstreams, () => _live);
        NoteSender sender = new(_mailbox, kinds, _log, Path.Combine(_root, "cards"), () => Now);

        _tools = NoteTools.Create(directory, sender, new NoteHistory(_log, _mailbox), _refresh).ToDictionary(tool => tool.Name);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public void Create_OffersTheThreeToolsByTheirNames()
    {
        Assert.That(_tools.Keys, Is.EquivalentTo(new[] { "list_cards", "send_note", "read_notes" }));
    }

    [Test]
    public async Task ListCards_GivesEachCardsStageAreaAndSessionStateAndLeavesArchivedCardsOut()
    {
        JsonObject listed = await CallAsync("list_cards", new JsonObject());

        Dictionary<string, JsonObject> cards = listed["cards"]!.AsArray().OfType<JsonObject>()
            .ToDictionary(card => (string)card["key"]!);

        Assert.Multiple(() =>
        {
            Assert.That((string?)listed["you"], Is.EqualTo("card-a"));
            Assert.That(cards.Keys, Does.Not.Contain("card-old"));
            Assert.That((string?)cards["card-a"]["session"], Is.EqualTo("working"));
            Assert.That((string?)cards["card-b"]["session"], Is.EqualTo("idle"));
            Assert.That((string?)cards["card-c"]["session"], Is.EqualTo("waiting on the owner"));
            Assert.That((string?)cards["card-d"]["session"], Is.EqualTo("none"));
            Assert.That(((string?)cards["card-b"]["title"], (string?)cards["card-b"]["stage"], (string?)cards["card-b"]["area"]),
                Is.EqualTo(("Card B", "Doing", "Work")));
        });
    }

    [Test]
    public async Task ListCards_IncludesArchivedCardsWhenAsked()
    {
        JsonObject listed = await CallAsync("list_cards", new JsonObject { ["includeArchived"] = true });

        Assert.That(listed["cards"]!.AsArray().Select(card => (string?)card!["key"]), Does.Contain("card-old"));
    }

    [Test]
    public async Task ListCards_TreatsASessionNoLongerRunningAsNone()
    {
        _live.RemoveAll(session => session.SessionId == SessionB);

        JsonObject listed = await CallAsync("list_cards", new JsonObject());

        Assert.That(listed["cards"]!.AsArray().Single(card => (string?)card!["key"] == "card-b")!["session"]!.GetValue<string>(),
            Is.EqualTo("none"));
    }

    [Test]
    public async Task SendNote_QueuesTheNoteByTitleAndAsksForARefresh()
    {
        JsonObject sent = await CallAsync("send_note", new JsonObject { ["to"] = "card b", ["text"] = "Rebased onto main." });

        SessionMessage message = _mailbox.Pending("card-b").Single();

        Assert.Multiple(() =>
        {
            Assert.That((string?)sent["messageId"], Is.EqualTo(message.Id));
            Assert.That((string?)sent["to"]!["key"], Is.EqualTo("card-b"));
            Assert.That(message.Text, Is.EqualTo("Note from card \"Card A\" (card-a): Rebased onto main."));
            Assert.That(_refresh.Reasons, Has.Count.EqualTo(1));
        });
    }

    [TestCase("card-a", "itself")]
    [TestCase("twin", "2 cards")]
    [TestCase("no-such-card", "No card has")]
    public async Task SendNote_ReturnsAnErrorResultAndQueuesNothing(string to, string expected)
    {
        JsonObject result = await _tools["send_note"].CallAsync(CallerA, new JsonObject { ["to"] = to, ["text"] = "hello" }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((bool?)result["isError"], Is.True);
            Assert.That(Text(result), Does.Contain(expected));
            Assert.That(_mailbox.Cards(), Is.Empty);
        });
    }

    [Test]
    public async Task ReadNotes_GivesQueuedHandedSeenAndGoneNewestFirst()
    {
        string queued = await SendAsync("card-b", "first");
        string handed = await SendAsync("card-c", "second");
        string seen = await SendAsync("card-d", "third");
        string gone = await SendAsync("card-b", "fourth");

        _mailbox.ClaimOne(handed, "cccccccc-1111-4222-8333-444455556666", HookEvents.PostToolUse, Now.AddMinutes(1));
        _mailbox.ClaimOne(seen, "dddddddd-1111-4222-8333-444455556666", HookEvents.UserPromptSubmit, Now.AddMinutes(1));
        _mailbox.Confirm(seen, Now.AddMinutes(2));
        _mailbox.Withdraw(gone, DateTimeOffset.UtcNow);

        JsonObject read = await CallAsync("read_notes", new JsonObject());
        List<JsonObject> notes = [.. read["notes"]!.AsArray().OfType<JsonObject>()];

        Assert.Multiple(() =>
        {
            Assert.That(notes.Select(note => (string?)note["messageId"]), Is.EquivalentTo(new[] { queued, handed, seen, gone }));
            Assert.That(notes.ToDictionary(note => (string)note["messageId"]!, note => (string?)note["state"]),
                Is.EquivalentTo(new Dictionary<string, string?>
                {
                    [queued] = "queued",
                    [handed] = "handed",
                    [seen] = "seen",
                    [gone] = "gone",
                }));
            Assert.That((string?)notes.Single(note => (string?)note["messageId"] == handed)["hookEvent"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That(notes.Select(note => (string?)note["direction"]), Is.All.EqualTo("sent"));
            Assert.That((string?)notes.Single(note => (string?)note["messageId"] == queued)["text"], Is.EqualTo("first"));
        });
    }

    [Test]
    public async Task ReadNotes_ShowsANoteTheCardReceivedWithItsSender()
    {
        string received = await SendAsync("card-a", "for you", new McpSession(SessionB, "card-b", "Card B"));

        JsonObject read = await CallAsync("read_notes", new JsonObject());
        JsonObject note = read["notes"]!.AsArray().OfType<JsonObject>().Single();

        Assert.That(((string?)note["messageId"], (string?)note["direction"], (string?)note["from"], (string?)note["title"], (string?)note["state"]),
            Is.EqualTo((received, "received", "card-b", "Card B", "queued")));
    }

    [Test]
    public async Task ReadNotes_LeavesOutNotesOlderThanSince()
    {
        await SendAsync("card-b", "old");

        JsonObject read = await CallAsync("read_notes", new JsonObject { ["since"] = Now.AddMinutes(1).ToString("O") });

        Assert.That(read["notes"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task ReadNotes_RefusesASinceThatIsNotATime()
    {
        JsonObject result = await _tools["read_notes"].CallAsync(CallerA, new JsonObject { ["since"] = "yesterday-ish" }, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.True);
    }

    [Test]
    public void Descriptors_SayWhatTheToolsDoWithoutWorkflowAdvice()
    {
        foreach (IMcpTool tool in _tools.Values)
        {
            string description = (string)tool.Descriptor["description"]!;

            Assert.That(description, Does.Not.Contain("should").IgnoreCase.And.Not.Contain("when you").IgnoreCase
                .And.Not.Contain("use this").IgnoreCase, tool.Name);
        }
    }

    private async Task<string> SendAsync(string to, string text, McpSession? caller = null)
    {
        JsonObject result = await _tools["send_note"].CallAsync(caller ?? CallerA, new JsonObject { ["to"] = to, ["text"] = text }, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.False, Text(result));

        return (string)JsonNode.Parse(Text(result))!["messageId"]!;
    }

    private async Task<JsonObject> CallAsync(string tool, JsonObject arguments)
    {
        JsonObject result = await _tools[tool].CallAsync(CallerA, arguments, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.False, Text(result));

        return (JsonObject)JsonNode.Parse(Text(result))!;
    }

    private static string Text(JsonObject result) => (string)result["content"]![0]!["text"]!;
}
