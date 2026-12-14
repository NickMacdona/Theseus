using System.Text.Json.Nodes;
using Theseus.Core.Attention;
using Theseus.Core.Domain;
using Theseus.Core.Mcp;
using Theseus.Core.Sessions;
using Theseus.Core.Stopping;

namespace Theseus.Tests.Mcp;

[TestFixture]
public class WhoAmIToolTests
{
    private const string SessionId = "5c5c5c5c-1111-4222-8333-444455556666";
    private const string CardKey = "sample-card";

    private string _directory = string.Empty;
    private Workstream? _card;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-whoami-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _card = Card(statusDocument: null);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task CallAsync_GivesThePinnedHandoverNotesTheStopRequestWouldName()
    {
        _card = Card(Path.Combine(_directory, "notes", "STATUS.md"));

        JsonNode result = await CallAsync();

        Assert.That((string?)result["handoverNotes"], Is.EqualTo(StopPath()).And.EqualTo(Path.Combine(_directory, "notes", "STATUS.md")));
    }

    [Test]
    public async Task CallAsync_GivesTheProposedHandoverNotesTheStopRequestWouldNameForACardWithNoneSettled()
    {
        JsonNode result = await CallAsync();

        Assert.That((string?)result["handoverNotes"], Is.EqualTo(StopPath()).And.EqualTo(Path.Combine(_directory, $"HANDOFF-{CardKey}.md")));
    }

    [Test]
    public async Task CallAsync_SaysTheHandoverNotesDoNotExistBeforeTheyAreWritten()
    {
        JsonNode result = await CallAsync();

        Assert.That((bool?)result["handoverNotesExist"], Is.False);
    }

    [Test]
    public async Task CallAsync_SaysTheHandoverNotesExistOnceTheyAreWritten()
    {
        string notes = Path.Combine(_directory, "STATUS.md");
        File.WriteAllText(notes, "Done so far.");
        _card = Card(notes);

        JsonNode result = await CallAsync();

        Assert.That((bool?)result["handoverNotesExist"], Is.True);
    }

    [Test]
    public async Task CallAsync_GivesTheCardsFileOnTheBoard()
    {
        JsonNode result = await CallAsync();

        Assert.That((string?)result["cardFile"], Is.EqualTo(CardFile(CardKey)));
    }

    [Test]
    public async Task CallAsync_RefusesWhenTheCardIsNoLongerOnTheBoard()
    {
        _card = null;

        JsonObject result = await Tool().CallAsync(new McpSession(SessionId, CardKey, "Sample card"), [], CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.True);
    }

    [Test]
    public void Descriptor_SaysWhatASessionWillLearn()
    {
        string description = (string)Tool().Descriptor["description"]!;

        Assert.That(description, Does.Contain("handover notes").And.Contain("card file"));
    }

    private WhoAmITool Tool() =>
        new(new WorkLog(Path.Combine(_directory, "work.jsonl")),
            key => _card is not null && key == _card.Key ? _card : null,
            CardFile);

    private string CardFile(string key) => Path.Combine(_directory, "workstreams", $"{key}.json");

    private async Task<JsonNode> CallAsync()
    {
        JsonObject result = await Tool().CallAsync(new McpSession(SessionId, CardKey, "Sample card"), [], CancellationToken.None);

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
    }

    private string StopPath()
    {
        LiveSession live = new(4242, SessionId, _directory, "Sample card", "busy", "cli", DateTimeOffset.UtcNow);
        Dictionary<string, string> names = new() { [SessionId] = "Sample card" };

        return StopSelection.ForWorkstream(_card!, new SessionRegistrySnapshot([live], 0, 0), names).Single().HandoffPath;
    }

    private Workstream Card(string? statusDocument) =>
        new(CardKey, "Sample card", "#208DD7", false, _directory, [], "Begin the work.", 0, "Doing", false, false, false,
            SessionId, [], statusDocument, DateTimeOffset.UtcNow);
}
