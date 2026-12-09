using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Mcp;

namespace Theseus.Tests.Events;

[TestFixture]
public class WatchPullRequestToolsTests
{
    private static readonly McpSession Session = new("7a7a7a7a-1111-4222-8333-444455556666", "card-one", "Card one");

    private string _folder = null!;
    private CardWatchStore _store = null!;
    private WatchBook _book = null!;
    private PullRequestFeed _feed = null!;
    private IMcpTool _watch = null!;
    private IMcpTool _unwatch = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Pr.TempFolder("tools");
        _store = new CardWatchStore(new CardDataStore(Path.Combine(_folder, "cards")));
        _book = new WatchBook(_store);
        _feed = new PullRequestFeed(new PullRequestLedgerFile(Path.Combine(_folder, "ledger.json")), new Pr.Clock());

        IReadOnlyList<IMcpTool> tools = WatchPullRequestTools.Create(_store, _book, _feed);

        _watch = tools.Single(tool => tool.Name == "watch_pull_request");
        _unwatch = tools.Single(tool => tool.Name == "unwatch_pull_request");
    }

    [TearDown]
    public void TearDown()
    {
        _feed.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public void Descriptor_RequiresTheUrlAndSaysWhatTheToolDoes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_watch.Descriptor["name"]!.GetValue<string>(), Is.EqualTo("watch_pull_request"));
            Assert.That(_watch.Descriptor["inputSchema"]!["required"]!.AsArray().Select(node => node!.GetValue<string>()), Is.EqualTo(new[] { "url" }));
            Assert.That(_watch.Descriptor["description"]!.GetValue<string>(), Does.StartWith("Adds a pull request to the list"));
            Assert.That(_unwatch.Descriptor["description"]!.GetValue<string>(), Does.StartWith("Removes a pull request from the list"));
        });
    }

    [Test]
    public async Task Watch_AddsTheAddressToTheCallingCardAndSaysItHasNotBeenSeenYet()
    {
        int changes = 0;
        _book.Changed += () => changes++;

        JsonNode result = await Call(_watch, Pr.Url);

        Assert.Multiple(() =>
        {
            Assert.That(result["isError"]!.GetValue<bool>(), Is.False);
            Assert.That(Body(result)["known"]!.GetValue<string>(), Is.EqualTo("not seen yet"));
            Assert.That(Body(result)["alreadyWatched"]!.GetValue<bool>(), Is.False);
            Assert.That(Body(result)["workstream"]!.GetValue<string>(), Is.EqualTo("card-one"));
            Assert.That(_book.Find("card-one")!.PullRequests, Is.EqualTo(new[] { Pr.Url }));
            Assert.That(changes, Is.EqualTo(1), "the event sources are told at once");
        });
    }

    [Test]
    public async Task Watch_IsKeptInTheCardsOwnDataSoItSurvivesARestart()
    {
        await Call(_watch, Pr.Url);

        CardWatchStore reopened = new(new CardDataStore(Path.Combine(_folder, "cards")));

        Assert.That((await reopened.GetAsync("card-one", CancellationToken.None)).Watched, Is.EqualTo(new[] { Pr.Url }));
    }

    [Test]
    public async Task Watch_TwiceChangesNothingTheSecondTime()
    {
        await Call(_watch, Pr.Url);
        int changes = 0;
        _book.Changed += () => changes++;

        JsonNode again = await Call(_watch, Pr.Url.ToUpperInvariant() + "/");

        Assert.That(Body(again)["alreadyWatched"]!.GetValue<bool>(), Is.True);
        Assert.That(_store.Watched("card-one"), Is.EqualTo(new[] { Pr.Url }));
        Assert.That(changes, Is.Zero);
    }

    [Test]
    public async Task Watch_ReturnsWhatTheLedgerHoldsForAPullRequestAlreadySeen()
    {
        await _feed.AcceptAsync(new EventLine.State(Pr.State(open: 2, checks:
        [
            Pr.Build("b1", PullRequestCheckState.Failed, name: "Validate"),
            Pr.Policy("p1", PullRequestCheckState.Passed),
        ])), CancellationToken.None);

        JsonNode known = Body(await Call(_watch, Pr.Url))["known"]!;

        Assert.Multiple(() =>
        {
            Assert.That(known["id"]!.GetValue<int>(), Is.EqualTo(123));
            Assert.That(known["repo"]!.GetValue<string>(), Is.EqualTo("sample-repo"));
            Assert.That(known["status"]!.GetValue<string>(), Is.EqualTo("active"));
            Assert.That(known["targetBranch"]!.GetValue<string>(), Is.EqualTo("main"));
            Assert.That(known["headCommit"]!.GetValue<string>(), Is.EqualTo(Pr.Head));
            Assert.That(known["buildChecks"]!.GetValue<string>(), Is.EqualTo("failed"));
            Assert.That(known["openThreads"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(known["checks"]!.AsArray().Select(check => $"{check!["name"]}|{check["kind"]}|{check["state"]}"),
                Is.EqualTo(new[] { "Validate|build|failed", "policy p1|policy|passed" }));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("pull request 123")]
    [TestCase("file:///c:/somewhere")]
    public async Task Watch_RefusesWhatIsNotAWebAddressAndWatchesNothing(string? url)
    {
        JsonNode result = await _watch.CallAsync(Session, url is null ? [] : new JsonObject { ["url"] = url }, CancellationToken.None);

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(_store.Watched("card-one"), Is.Empty);
    }

    [Test]
    public async Task Unwatch_RemovesWhatTheCardRegistered()
    {
        await Call(_watch, Pr.Url);

        JsonNode result = Body(await Call(_unwatch, Pr.Url));

        Assert.Multiple(() =>
        {
            Assert.That(result["removed"]!.GetValue<bool>(), Is.True);
            Assert.That(result["watching"]!.GetValue<bool>(), Is.False);
            Assert.That(_store.Watched("card-one"), Is.Empty);
            Assert.That(_book.Find("card-one"), Is.Null);
        });
    }

    [Test]
    public async Task Unwatch_OfSomethingNeverRegisteredChangesNothing()
    {
        JsonNode result = Body(await Call(_unwatch, Pr.Url));

        Assert.That(result["removed"]!.GetValue<bool>(), Is.False);
        Assert.That(result["watching"]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public async Task Unwatch_SaysAPullRequestThePromptMentionsIsStillWatched()
    {
        _book.Replace([new CardWatchInputs("card-one", null, [], [Pr.Url])]);
        await Call(_watch, Pr.Url);

        JsonNode result = Body(await Call(_unwatch, Pr.Url));

        Assert.That(result["removed"]!.GetValue<bool>(), Is.True);
        Assert.That(result["watching"]!.GetValue<bool>(), Is.True);
        Assert.That(result["reason"]!.GetValue<string>(), Does.Contain("prompt"));
    }

    private static Task<JsonObject> Call(IMcpTool tool, string url) =>
        tool.CallAsync(Session, new JsonObject { ["url"] = url }, CancellationToken.None);

    private static JsonNode Body(JsonNode result) => JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!;
}
