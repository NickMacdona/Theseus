using System.Text.Json.Nodes;
using Theseus.Core.Mcp;
using Theseus.Core.Review;
using Theseus.Tests.Events;

namespace Theseus.Tests.ReviewDiff;

/// <summary>The session's three tools over a card's board threads, and what they refuse.</summary>
[TestFixture]
public class BoardReviewToolsTests
{
    private BoardRig _rig = null!;

    [SetUp]
    public void SetUp() => _rig = new BoardRig();

    [TearDown]
    public void TearDown() => _rig?.Dispose();

    [Test]
    public void Create_OffersExactlyListReplyAndResolveAndNoWayToDeleteOrEdit()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_rig.Tools.Select(tool => tool.Name), Is.EqualTo(new[]
            {
                "board_review_threads", "reply_board_review_thread", "resolve_board_review_thread",
            }));

            foreach (IMcpTool tool in _rig.Tools)
            {
                string properties = tool.Descriptor["inputSchema"]!["properties"]!.ToJsonString();

                Assert.That(properties, Does.Not.Contain("comment_id").And.Not.Contain("commentId").And.Not.Contain("delete"), tool.Name);
                Assert.That(((string)tool.Descriptor["description"]!).ToLowerInvariant(),
                    Does.Not.Contain("use this").And.Not.Contain("call this").And.Not.Contain(" when you"), "says what it does, not when to use it");
            }
        });
    }

    [Test]
    public async Task List_ReturnsEachThreadWithItsPlacePickedLinesPositionAndComments()
    {
        await _rig.ThreadAsync();

        JsonObject result = Parsed(await CallAsync(BoardReviewTools.ListName, []));
        JsonObject thread = result["threads"]!.AsArray().Single()!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((string?)result["workstream"], Is.EqualTo(BoardRig.Card));
            Assert.That(((string?)thread["id"], (string?)thread["status"], (string?)thread["repository"], (string?)thread["file"], (string?)thread["side"]),
                Is.EqualTo(("B1", "open", BoardRig.Repo, BoardRig.File, "new")));
            Assert.That(((int?)thread["startLine"], (int?)thread["endLine"], (string?)thread["commit"]), Is.EqualTo(((int?)40, (int?)41, Pr.Head)));
            Assert.That(thread["pickedLines"]!.AsArray().Select(line => (string?)line), Is.EqualTo(new[] { "for (int index = 1; index < count; index++)", "{" }));
            Assert.That((string?)thread["position"], Is.EqualTo("unknown"), "the sample thread has no worktree to read");
            Assert.That(thread["comments"]!.AsArray().Single()!.ToJsonString(), Is.EqualTo(
                new JsonObject { ["id"] = 1, ["author"] = "owner", ["at"] = "2030-01-02T09:00:00Z", ["text"] = BoardRig.Ask }.ToJsonString()));
        });
    }

    [Test]
    public async Task List_FiltersByStatusAndRefusesAnUnknownOne()
    {
        BoardThread thread = await _rig.ThreadAsync();
        await _rig.ThreadAsync("A second thread, which stays open.", 42, 43);
        await _rig.Service.ResolveAsync(BoardRig.Card, thread.Id, BoardAuthor.Owner, null, null, CancellationToken.None);

        JsonObject open = Parsed(await CallAsync(BoardReviewTools.ListName, new JsonObject { ["status"] = "open" }));
        JsonObject refused = await CallAsync(BoardReviewTools.ListName, new JsonObject { ["status"] = "closed" });

        Assert.Multiple(() =>
        {
            Assert.That(open["threads"]!.AsArray().Select(listed => (string?)listed!["id"]), Is.EqualTo(new[] { "B2" }));
            Assert.That(((bool?)refused["isError"], Text(refused)), Is.EqualTo(((bool?)true, "status is 'closed'; it must be open or resolved, or left out.")));
        });
    }

    [Test]
    public async Task Reply_AppendsTheSessionsCommentAndLeavesTheOwnersAsItWas()
    {
        BoardThread thread = await _rig.ThreadAsync();
        _rig.Clock.UtcNow = Pr.T0.AddMinutes(3);

        JsonObject result = Parsed(await CallAsync(BoardReviewTools.ReplyName, new JsonObject { ["thread"] = "b1", ["text"] = "  It skips the header row.  " }));
        BoardThread after = _rig.Store.Held(BoardRig.Card)!.Find(thread.Id)!;

        Assert.Multiple(() =>
        {
            Assert.That(((string?)result["thread"], (int?)result["commentId"], (string?)result["status"]), Is.EqualTo(("B1", (int?)2, "open")));
            Assert.That(after.Comments, Is.EqualTo(new[]
            {
                thread.Comments[0],
                new BoardComment(2, BoardAuthor.Session, Pr.T0.AddMinutes(3), "It skips the header row.", BoardRig.SessionId),
            }));
        });
    }

    [Test]
    public async Task Reply_RefusesAThreadTheWorkstreamDoesNotHaveNamingTheOnesItHas()
    {
        await _rig.ThreadAsync();

        JsonObject refused = await CallAsync(BoardReviewTools.ReplyName, new JsonObject { ["thread"] = "B9", ["text"] = "A reply to nothing." });

        Assert.That(((bool?)refused["isError"], Text(refused)),
            Is.EqualTo(((bool?)true, "Workstream card-one has no board review thread 'B9'. Its threads: B1.")));
    }

    [Test]
    public async Task Reply_RefusesAnEmptyTextAndAMissingThread()
    {
        await _rig.ThreadAsync();

        JsonObject empty = await CallAsync(BoardReviewTools.ReplyName, new JsonObject { ["thread"] = "B1", ["text"] = "  " });
        JsonObject missing = await CallAsync(BoardReviewTools.ReplyName, new JsonObject { ["text"] = "No thread named." });

        Assert.Multiple(() =>
        {
            Assert.That(((bool?)empty["isError"], Text(empty)), Is.EqualTo(((bool?)true, "The comment is empty.")));
            Assert.That(((bool?)missing["isError"], Text(missing)),
                Is.EqualTo(((bool?)true, "thread is required: the id of a board review thread, for example B3.")));
            Assert.That(_rig.Store.Held(BoardRig.Card)!.Threads.Single().Comments, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Reply_FromAnotherWorkstreamsSessionCannotReachTheThread()
    {
        await _rig.ThreadAsync();

        JsonObject refused = await _rig.Tool(BoardReviewTools.ReplyName).CallAsync(
            new McpSession("9b9b9b9b-1111-4222-8333-444455556666", "card-two", "Card two"),
            new JsonObject { ["thread"] = "B1", ["text"] = "A reply from elsewhere." }, CancellationToken.None);

        Assert.That(((bool?)refused["isError"], Text(refused)), Is.EqualTo(((bool?)true, "Workstream card-two has no board review threads.")));
    }

    [Test]
    public async Task Resolve_MarksTheThreadResolvedWithAnOptionalClosingCommentAndRefusesASecondTime()
    {
        await _rig.ThreadAsync();

        JsonObject result = Parsed(await CallAsync(BoardReviewTools.ResolveName, new JsonObject { ["thread"] = "B1", ["text"] = "Renamed the constant." }));
        JsonObject again = await CallAsync(BoardReviewTools.ResolveName, new JsonObject { ["thread"] = "B1" });
        BoardThread after = _rig.Store.Held(BoardRig.Card)!.Threads.Single();

        Assert.Multiple(() =>
        {
            Assert.That(((string?)result["thread"], (string?)result["status"], (int?)result["commentId"]), Is.EqualTo(("B1", "resolved", (int?)2)));
            Assert.That((after.Status, after.Comments[^1].Author, after.Comments[^1].Text),
                Is.EqualTo((BoardThreadStatus.Resolved, BoardAuthor.Session, "Renamed the constant.")));
            Assert.That(((bool?)again["isError"], Text(again)), Is.EqualTo(((bool?)true, "Board review thread B1 is already resolved.")));
        });
    }

    private Task<JsonObject> CallAsync(string tool, JsonObject arguments) =>
        _rig.Tool(tool).CallAsync(BoardRig.Session, arguments, CancellationToken.None);

    private static string Text(JsonObject result) => (string)result["content"]![0]!["text"]!;

    private static JsonObject Parsed(JsonObject result)
    {
        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse(Text(result))!.AsObject();
    }
}
