using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Mcp;
using Theseus.Core.Review;
using Theseus.Tests.Events;

namespace Theseus.Tests.Review;

[TestFixture]
public class ReviewThreadsToolTests
{
    private const string Reply = "Renamed it to ThreadsFor and moved the lookup into the store as asked.";

    private static readonly string OtherUrl = Pr.Url.Replace("123", "124", StringComparison.Ordinal);

    private ReviewRig _rig = null!;
    private ReviewThreadsTool _tool = null!;

    [SetUp]
    public async Task SetUp()
    {
        _rig = new ReviewRig();
        _tool = new ReviewThreadsTool(_rig.Service, _rig.PendingIds);

        await _rig.WatchAsync((ReviewRig.Card, Pr.Url), (ReviewRig.Card, OtherUrl));
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        _rig.SessionSent(ReviewRig.SessionId, new JsonObject { ["content"] = Reply });
        await _rig.SendAsync(ReviewRig.Thread(threadId: 1, comments: [ReviewRig.Owner(1, "Please rename this method.", 4), ReviewRig.Owner(2, Reply, 5)]));
        await _rig.SendAsync(ReviewRig.Thread(threadId: 2, status: PullRequestThreadStatus.Resolved, comments: ReviewRig.Owner(3, "Old.", -600)));
        await _rig.SendAsync(ReviewRig.Thread(threadId: 3, pullRequest: ReviewRig.PullRequest(124, OtherUrl, "Second change"),
            comments: ReviewRig.Colleague(4, "Looks fine.", 5)));
        await _rig.DeliverAsync();
    }

    [TearDown]
    public void TearDown() => _rig.Dispose();

    [Test]
    public async Task CallAsync_ReturnsTheThreadsOfEveryWatchedPullRequestWithWhatTheBoardJudged()
    {
        JsonObject result = await CallAsync(new JsonObject());
        JsonArray pullRequests = Body(result)["pullRequests"]!.AsArray();
        JsonObject thread = pullRequests[0]!["threads"]![0]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((bool?)result["isError"], Is.False);
            Assert.That(pullRequests.Select(pullRequest => (int?)pullRequest!["id"]), Is.EqualTo(new int?[] { 123, 124 }));
            Assert.That(pullRequests[0]!["threads"]!.AsArray().Select(item => (int?)item!["threadId"]), Is.EqualTo(new int?[] { 1, 2 }));
            Assert.That(((string?)thread["status"], (string?)thread["file"], (int?)thread["line"], (string?)thread["commit"]),
                Is.EqualTo(("open", ReviewRig.File, (int?)42, Pr.Head)));
            Assert.That(thread["comments"]!.AsArray().Select(comment => ((string?)comment!["text"], (bool?)comment["sentByThisSession"], (string?)comment["delivery"])),
                Is.EqualTo(new[]
                {
                    ("Please rename this method.", (bool?)false, "waiting"),
                    (Reply, (bool?)true, "not delivered: sent by this card's session"),
                }));
            Assert.That(((string?)thread["comments"]![0]!["author"], (bool?)thread["comments"]![0]!["isOwner"], (string?)thread["comments"]![0]!["at"]),
                Is.EqualTo((ReviewRig.OwnerName, (bool?)true, "2030-01-02T09:04:00Z")));
        });
    }

    [Test]
    public async Task CallAsync_KeepsOnlyThePullRequestAndStatusAskedFor()
    {
        JsonObject body = Body(await CallAsync(new JsonObject { ["pull_request"] = Pr.Url + "/", ["status"] = "resolved" }));

        Assert.That(body["pullRequests"]!.AsArray().Single()!["threads"]!.AsArray().Select(item => (int?)item!["threadId"]),
            Is.EqualTo(new int?[] { 2 }));
    }

    [Test]
    public async Task CallAsync_RefusesAPullRequestTheWorkstreamDoesNotWatch()
    {
        JsonObject result = await CallAsync(new JsonObject { ["pull_request"] = "https://example.test/other/pullrequest/9" });

        Assert.That((bool?)result["isError"], Is.True);
        Assert.That(Text(result), Does.Contain("holds no review threads for https://example.test/other/pullrequest/9"));
    }

    [Test]
    public async Task CallAsync_RefusesAnUnknownStatus()
    {
        JsonObject result = await CallAsync(new JsonObject { ["status"] = "closed" });

        Assert.That((bool?)result["isError"], Is.True);
    }

    [Test]
    public void Descriptor_NamesTheToolAndRequiresNothing()
    {
        JsonObject descriptor = _tool.Descriptor;

        Assert.That((string?)descriptor["name"], Is.EqualTo("review_threads"));
        Assert.That(descriptor["inputSchema"]!["required"], Is.Null);
    }

    private Task<JsonObject> CallAsync(JsonObject arguments) =>
        _tool.CallAsync(new McpSession(ReviewRig.SessionId, ReviewRig.Card, "Card one"), arguments, CancellationToken.None);

    private static string Text(JsonObject result) => (string)result["content"]![0]!["text"]!;

    private static JsonObject Body(JsonObject result) => JsonNode.Parse(Text(result))!.AsObject();
}
