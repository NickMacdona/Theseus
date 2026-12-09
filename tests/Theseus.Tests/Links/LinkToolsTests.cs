using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Links;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Tests.Events;
using Theseus.Tests.Notes;
using static Theseus.Tests.Links.LinkFixture;

namespace Theseus.Tests.Links;

[TestFixture]
public class LinkToolsTests
{
    private static readonly McpSession CallerW = new(SessionW, W, "Waiting work");
    private static readonly McpSession CallerB = new("session-b", B, "Blocking work");

    private LinkFixture _fixture = null!;
    private NoteFixtures.RecordingRefresh _refresh = null!;
    private Dictionary<string, IMcpTool> _tools = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new LinkFixture();
        _refresh = new NoteFixtures.RecordingRefresh();

        NoteFixtures.FixedDirectory directory = new(
            NoteFixtures.Card(W, Title(W)), NoteFixtures.Card(B, Title(B)), NoteFixtures.Card(C, Title(C)));

        _tools = LinkTools.Create(_fixture.Book, directory, _refresh, () => _fixture.Clock.UtcNow).ToDictionary(tool => tool.Name);
    }

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public void Create_OffersBlockOnUnblockAndBlockers() =>
        Assert.That(_tools.Keys, Is.EqualTo(new[] { "block_on", "unblock", "blockers" }));

    [Test]
    public void Descriptors_SayWhatEachToolDoesWithoutSayingWhenToUseIt()
    {
        foreach (IMcpTool tool in _tools.Values)
        {
            string description = (string)tool.Descriptor["description"]!;

            Assert.That(description, Does.Not.Contain("Use this").IgnoreCase.And.Not.Contain("should").IgnoreCase.And.Not.Contain("when you").IgnoreCase,
                tool.Name);
        }
    }

    [Test]
    public async Task BlockOn_ByACardsTitleMakesAnOpenLinkOnTheCallingCard()
    {
        _fixture.Watch(B, Pr.Url);
        await _fixture.Feed.PlayAsync(Pr.State());

        JsonObject result = await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = "blocking WORK", ["reason"] = "needs the schema" });
        JsonObject link = result["link"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((string?)result["card"], Is.EqualTo(W));
            Assert.That((string?)link["state"], Is.EqualTo("open"));
            Assert.That((string?)link["id"], Does.StartWith("L"));
            Assert.That(link["blocker"]!.ToJsonString(), Is.EqualTo("""{"kind":"card","key":"card-b","title":"Blocking work"}"""));
            Assert.That((string?)link["reason"], Is.EqualTo("needs the schema"));
            Assert.That((string?)link["madeBy"], Is.EqualTo($"session {SessionW}"));
            Assert.That(link["pullRequests"]!.ToJsonString(), Is.EqualTo(
                """[{"id":123,"repo":"sample-repo","title":"Add the thing","url":"https://example.test/sample-org/sample-repo/pullrequest/123","status":"active"}]"""));
            Assert.That((bool?)result["alreadyLinked"], Is.False);
            Assert.That(result["openBlockers"]!.AsArray().Select(open => (string?)open!["id"]), Is.EqualTo(new[] { (string?)link["id"] }));
            Assert.That(_refresh.Reasons, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task BlockOn_APullRequestAlreadyMergedSaysTheLinkIsCleared()
    {
        await _fixture.Feed.PlayAsync(Pr.State(), Merged());

        JsonObject result = await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = Pr.Url });
        JsonObject link = result["link"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((string?)link["state"], Is.EqualTo("cleared"));
            Assert.That((string?)link["closedBy"], Does.StartWith("already merged when the link was made: pull request 123"));
            Assert.That(result["openBlockers"]!.AsArray(), Is.Empty);
        });
    }

    [Test]
    public async Task BlockOn_APullRequestNoCardWatchesHasTheCardWatchItAndSaysSo()
    {
        JsonObject result = await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = Pr.Url });

        Assert.Multiple(() =>
        {
            Assert.That((string?)result["link"]!["watching"],
                Is.EqualTo("This card watches the pull request because of this link, and stops when the link closes."));
            Assert.That(result["link"]!["unwatched"], Is.Null);
            Assert.That(_fixture.Watches.Find(W)!.PullRequests, Is.EqualTo(new[] { Pr.Url }));
            Assert.That(result["link"]!["pullRequests"]!.ToJsonString(), Is.EqualTo($$"""[{"url":"{{Pr.Url}}","status":"not seen yet"}]"""));
        });
    }

    [Test]
    public async Task BlockOn_APullRequestTheCardAlreadyWatchesSaysNothingOfWatching()
    {
        await _fixture.WatchList.WatchAsync(W, Pr.Url, CancellationToken.None);

        JsonObject result = await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = Pr.Url });

        Assert.That(result["link"]!["watching"], Is.Null);
        Assert.That(result["link"]!["unwatched"], Is.Null);
    }

    [Test]
    public async Task Blockers_OfAPullRequestLinkWhoseWatchASessionTookAwaySaysNoSourceReportsIt()
    {
        await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = Pr.Url });
        await _fixture.WatchList.UnwatchAsync(W, Pr.Url, CancellationToken.None);

        JsonObject result = await CallAsync(CallerW, "blockers", new JsonObject());

        Assert.That((string?)result["blockedBy"]![0]!["unwatched"], Is.EqualTo("No card watches this pull request, so no event source reports it."));
    }

    [TestCase("", "blocker is required: a card key, a card's exact title, or a pull request's web address.")]
    [TestCase("nobody", "No card has the key or title 'nobody'. Cards: card-w (\"Waiting work\"), card-b (\"Blocking work\"), card-c (\"Third work\").")]
    [TestCase("card-w", "A card cannot block on itself: card \"Waiting work\" (card-w) was named as its own blocker.")]
    public async Task BlockOn_IsRefusedAsAToolError(string blocker, string refusal)
    {
        JsonObject result = await _tools["block_on"].CallAsync(CallerW, new JsonObject { ["blocker"] = blocker }, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.True);
        Assert.That((string?)result["content"]![0]!["text"], Is.EqualTo(refusal));
    }

    [Test]
    public async Task Unblock_WithdrawsALinkTheCallingCardMadeAndListsWhatIsLeft()
    {
        string first = (string)(await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = B }))["link"]!["id"]!;
        string second = (string)(await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = C }))["link"]!["id"]!;

        JsonObject result = await CallAsync(CallerW, "unblock", new JsonObject { ["id"] = first });

        Assert.That((string?)result["link"]!["state"], Is.EqualTo("withdrawn"));
        Assert.That(result["openBlockers"]!.AsArray().Select(open => (string?)open!["id"]), Is.EqualTo(new[] { second }));
    }

    [Test]
    public async Task Unblock_OfAnotherCardsLinkIsAToolError()
    {
        string id = (string)(await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = B }))["link"]!["id"]!;

        JsonObject result = await _tools["unblock"].CallAsync(CallerB, new JsonObject { ["id"] = id }, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.True);
        Assert.That((string?)result["content"]![0]!["text"], Is.EqualTo($"Link {id} is on card card-w, not on this session's card card-b."));
    }

    [Test]
    public async Task Blockers_ListsOpenAndRecentlyClosedLinksAndTheCardsThisCardBlocks()
    {
        _fixture.Watch(W, Url124);
        await _fixture.Feed.PlayAsync(Pr.State());
        string open = (string)(await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = B }))["link"]!["id"]!;
        string closed = (string)(await CallAsync(CallerW, "block_on", new JsonObject { ["blocker"] = Pr.Url }))["link"]!["id"]!;
        await _fixture.Feed.PlayAsync(Merged());
        string blocked = (string)(await CallAsync(CallerB, "block_on", new JsonObject { ["blocker"] = Url124, ["reason"] = "waits for W" }))["link"]!["id"]!;

        JsonObject result = await CallAsync(CallerW, "blockers", []);

        Assert.Multiple(() =>
        {
            Assert.That(result["blockedBy"]!.AsArray().Select(link => (string?)link!["id"]), Is.EqualTo(new[] { open }));
            Assert.That(result["recentlyClosed"]!.AsArray().Select(link => ((string?)link!["id"], (string?)link["state"])),
                Is.EqualTo(new[] { ((string?)closed, (string?)"cleared") }));
            Assert.That((string?)result["recentlyClosed"]![0]!["closedBy"], Is.EqualTo(
                "pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4"));
            Assert.That(result["blocks"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject
            {
                ["link"] = blocked,
                ["card"] = B,
                ["title"] = "Blocking work",
                ["via"] = "pull request",
                ["pullRequest"] = Url124,
                ["reason"] = "waits for W",
            }).ToJsonString()));
        });
    }

    private async Task<JsonObject> CallAsync(McpSession session, string tool, JsonObject arguments)
    {
        JsonObject result = await _tools[tool].CallAsync(session, arguments, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();
    }
}
