using System.Text.Json.Nodes;
using Theseus.Core.Inbox;
using Theseus.Core.Mcp;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class InboxToolsTests
{
    private static readonly McpSession Asking = new(InboxBed.Session, InboxBed.Card, "Card one");
    private static readonly McpSession Other = new("session-2", InboxBed.OtherCard, "Card two");

    private InboxBed _bed = null!;
    private Dictionary<string, IMcpTool> _tools = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new InboxBed();
        _tools = InboxTools.Create(_bed.Service).ToDictionary(tool => tool.Name);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public void Create_OffersTheFourToolsUnderTheirNames() =>
        Assert.That(_tools.Keys, Is.EquivalentTo(new[] { "ask_owner", "human_step", "inbox_status", "withdraw_inbox_item" }));

    [Test]
    public void Descriptors_DescribeWhatTheToolDoesAndRequireTheirArguments()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Required("ask_owner"), Is.EqualTo(new[] { "question" }));
            Assert.That(Required("human_step"), Is.EqualTo(new[] { "description" }));
            Assert.That(Required("withdraw_inbox_item"), Is.EqualTo(new[] { "id" }));
            Assert.That((string?)_tools["ask_owner"].Descriptor["inputSchema"]!["properties"]!["options"]!["type"], Is.EqualTo("array"));
            Assert.That(_tools.Values.Select(tool => (string?)tool.Descriptor["description"]),
                Has.None.Contain("should").IgnoreCase, "a description says what a tool does, not when to use it");
            Assert.That(_tools.Values.Select(tool => (string?)tool.Descriptor["description"]),
                Has.None.Contain("when you").IgnoreCase);
        });
    }

    [Test]
    public async Task AskOwner_RecordsTheQuestionAndReturnsAtOnceWithItsId()
    {
        JsonObject result = await CallAsync("ask_owner", Asking, new JsonObject
        {
            ["question"] = "Which port?",
            ["options"] = new JsonArray("8080", "9090"),
        });

        JsonObject body = Body(result);
        InboxItem stored = (await _bed.Inbox.ListOpenAsync(CancellationToken.None)).Single();

        Assert.Multiple(() =>
        {
            Assert.That((bool?)result["isError"], Is.False);
            Assert.That((string?)body["id"], Is.EqualTo(stored.Id));
            Assert.That((string?)body["state"], Is.EqualTo("open"));
            Assert.That((bool?)body["recorded"], Is.True);
            Assert.That((bool?)body["matchedOpenItem"], Is.False);
            Assert.That((stored.CardKey, stored.SessionId, stored.Options), Is.EqualTo((InboxBed.Card, InboxBed.Session, new[] { "8080", "9090" })));
        });
    }

    [Test]
    public async Task AskOwner_AgainWhileOpenReturnsTheSameIdAndSaysItMatched()
    {
        JsonObject first = Body(await CallAsync("ask_owner", Asking, new JsonObject { ["question"] = "Which port?" }));
        JsonObject again = Body(await CallAsync("ask_owner", Asking, new JsonObject { ["question"] = "which  port?" }));

        Assert.That(((string?)again["id"], (bool?)again["matchedOpenItem"], (int?)again["askedCount"]),
            Is.EqualTo(((string?)first["id"], (bool?)true, (int?)2)));
    }

    [Test]
    public async Task AskOwner_WithOptionsThatAreNotStringsIsAnErrorResult()
    {
        JsonObject result = await CallAsync("ask_owner", Asking, new JsonObject
        {
            ["question"] = "Which port?",
            ["options"] = new JsonArray(8080),
        });

        Assert.That((bool?)result["isError"], Is.True);
        Assert.That(await _bed.Inbox.ListOpenAsync(CancellationToken.None), Is.Empty);
    }

    [Test]
    public async Task HumanStep_RecordsAStepAndReturnsItsId()
    {
        JsonObject body = Body(await CallAsync("human_step", Asking, new JsonObject { ["description"] = "Log in to the registry" }));

        InboxItem stored = (await _bed.Inbox.ListOpenAsync(CancellationToken.None)).Single();
        Assert.That(((string?)body["id"], stored.Kind), Is.EqualTo((stored.Id, InboxItemKind.Step)));
    }

    [Test]
    public async Task InboxStatus_ListsTheCallingCardsOpenItemsOnly()
    {
        InboxItem mine = await _bed.AskAsync("Which port?");
        await _bed.AskAsync("Not mine", InboxBed.OtherCard);

        JsonObject body = Body(await CallAsync("inbox_status", Asking, new JsonObject()));

        Assert.That(body["open"]!.AsArray().Select(item => (string?)item!["id"]), Is.EqualTo(new[] { mine.Id }));
    }

    [Test]
    public async Task InboxStatus_WithAnIdReturnsTheAnswerOnceClosed()
    {
        InboxItem item = await _bed.AskAsync("Which port?");
        await _bed.Service.AnswerAsync(InboxBed.Card, item.Id, "8080", CancellationToken.None);

        JsonObject body = Body(await CallAsync("inbox_status", Asking, new JsonObject { ["id"] = item.Id }));

        Assert.That(((string?)body["state"], (string?)body["answer"], (string?)body["closedBy"]),
            Is.EqualTo(("answered", "8080", "owner")));
    }

    [Test]
    public async Task InboxStatus_WithAnIdOfAnotherCardIsAnErrorResult()
    {
        InboxItem item = await _bed.AskAsync("Which port?");

        JsonObject result = await CallAsync("inbox_status", Other, new JsonObject { ["id"] = item.Id });

        Assert.That((bool?)result["isError"], Is.True);
    }

    [Test]
    public async Task Withdraw_ClosesTheCallingCardsItem()
    {
        InboxItem item = await _bed.AskAsync("Which port?");

        JsonObject body = Body(await CallAsync("withdraw_inbox_item", Asking, new JsonObject { ["id"] = item.Id }));

        Assert.That(((string?)body["state"], (string?)body["closedBy"]), Is.EqualTo(("dropped", "session")));
    }

    [Test]
    public async Task Withdraw_OfAnotherCardsItemIsAnErrorResultAndLeavesItOpen()
    {
        InboxItem item = await _bed.AskAsync("Which port?");

        JsonObject result = await CallAsync("withdraw_inbox_item", Other, new JsonObject { ["id"] = item.Id });

        Assert.That((bool?)result["isError"], Is.True);
        Assert.That((await _bed.Inbox.FindAsync(InboxBed.Card, item.Id, CancellationToken.None))!.IsOpen, Is.True);
    }

    [Test]
    public async Task Withdraw_OfAClosedItemIsAnErrorResult()
    {
        InboxItem item = await _bed.AskAsync("Which port?");
        await _bed.Service.DropAsync(InboxBed.Card, item.Id, CancellationToken.None);

        JsonObject result = await CallAsync("withdraw_inbox_item", Asking, new JsonObject { ["id"] = item.Id });

        Assert.That(((bool?)result["isError"], Text(result)), Is.EqualTo(((bool?)true, $"Inbox item {item.Id} is already dropped.")));
    }

    private Task<JsonObject> CallAsync(string tool, McpSession session, JsonObject arguments) =>
        _tools[tool].CallAsync(session, arguments, CancellationToken.None);

    private string?[] Required(string tool) =>
        [.. _tools[tool].Descriptor["inputSchema"]!["required"]!.AsArray().Select(node => (string?)node)];

    private static string Text(JsonObject result) => (string)result["content"]![0]!["text"]!;

    private static JsonObject Body(JsonObject result) => JsonNode.Parse(Text(result))!.AsObject();
}
