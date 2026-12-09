using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Pack;
using Theseus.Core.Review;
using Theseus.Tests.Events;

namespace Theseus.Tests.ReviewDiff;

/// <summary>Mirroring a board thread through the pack's action: when it can be, the payload, and each way the action can end.</summary>
[TestFixture]
public class BoardMirroringTests
{
    private static readonly object[] NotMirrored =
    [
        new object[] { new PackActionResult.NotOk("the host refused the comment", null), "declined", "Not mirrored: the pack's action declined: the host refused the comment" },
        new object[] { new PackActionResult.UnexpectedOutput("stdout is JSON but not an object.", "[]", string.Empty), "unexpected-output",
            "Not marked as mirrored: the pack's action exited 0 but did not answer as expected (stdout is JSON but not an object.)" },
        new object[] { new PackActionResult.NonZeroExit(3, string.Empty, "sample failure\nmore"), "failed",
            "Not mirrored: the pack's action failed with exit code 3: sample failure" },
        new object[] { new PackActionResult.TimedOut(TimeSpan.FromSeconds(30), string.Empty, string.Empty), "timed-out",
            "Not marked as mirrored: the pack's action did not finish within 30 seconds and was stopped" },
        new object[] { new PackActionResult.CouldNotStart("Could not start 'sample-action': not found"), "could-not-start",
            "Not mirrored: the pack's action could not be started: Could not start 'sample-action': not found" },
    ];

    [Test]
    public async Task MirrorAsync_RunsTheActionWithThePullRequestThePlaceAndTheCommentsAndMarksTheThreadMirroredOnOk()
    {
        using BoardRig rig = new();
        await rig.ReportPullRequestAsync();
        BoardThread thread = await rig.ThreadAsync();
        await rig.Service.ReplyAsync(BoardRig.Card, thread.Id, "It skips the header row.", BoardRig.SessionId, CancellationToken.None);
        rig.Clock.UtcNow = Pr.T0.AddMinutes(4);

        BoardMirrorResult result = await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        BoardThread after = rig.Store.Held(BoardRig.Card)!.Threads.Single();
        (PackAction action, string payload) = rig.Runner.Runs.Single();

        Assert.Multiple(() =>
        {
            Assert.That(action.Name, Is.EqualTo("review.mirror-thread"));
            Assert.That(JsonNode.Parse(payload)!.ToJsonString(), Is.EqualTo(new JsonObject
            {
                ["version"] = 1,
                ["pullRequest"] = new JsonObject { ["url"] = Pr.Url, ["repo"] = Pr.Repo, ["id"] = 123 },
                ["thread"] = new JsonObject
                {
                    ["id"] = "B1", ["hostThread"] = null, ["file"] = BoardRig.File, ["oldFile"] = null, ["side"] = "new",
                    ["startLine"] = 40, ["endLine"] = 41, ["commit"] = Pr.Head, ["status"] = "open",
                },
                ["comments"] = new JsonArray(
                    new JsonObject { ["id"] = 1, ["author"] = "owner", ["text"] = BoardRig.Ask, ["at"] = "2030-01-02T09:00:00Z" },
                    new JsonObject { ["id"] = 2, ["author"] = "session", ["text"] = "It skips the header row.", ["at"] = "2030-01-02T09:00:00Z" }),
            }.ToJsonString()));
            Assert.That(result, Is.EqualTo(new BoardMirrorResult(true, "ok", "Mirrored to pull request 123: posted",
                "https://example.test/sample-org/sample-repo/pullrequest/123#thread-900")));
            Assert.That(after.Mirror, Is.EqualTo(new BoardMirror(Pr.Url, 123, "https://example.test/sample-org/sample-repo/pullrequest/123#thread-900", Pr.T0.AddMinutes(4))));
            Assert.That(after.Comments.Select(comment => comment.Mirrored), Is.All.True);
        });
    }

    [TestCaseSource(nameof(NotMirrored))]
    public async Task MirrorAsync_SaysEachOtherWayTheActionEndedApartAndDoesNotMarkTheThread(PackActionResult ended, string outcome, string words)
    {
        using BoardRig rig = new();
        await rig.ReportPullRequestAsync();
        BoardThread thread = await rig.ThreadAsync();
        rig.Runner.Result = ended;

        BoardMirrorResult result = await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        BoardThread after = rig.Store.Held(BoardRig.Card)!.Threads.Single();

        Assert.Multiple(() =>
        {
            Assert.That((result.Mirrored, result.Outcome, result.Words), Is.EqualTo((false, outcome, words)));
            Assert.That((after.Mirror, after.Comments.Single().Mirrored), Is.EqualTo(((BoardMirror?)null, false)));
        });
    }

    [Test]
    public async Task MirrorAsync_ASecondTimePostsOnlyWhatIsNewAndNamesTheHostThread()
    {
        using BoardRig rig = new();
        await rig.ReportPullRequestAsync();
        BoardThread thread = await rig.ThreadAsync();
        await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);

        BoardMirrorResult nothing = await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        await rig.Service.AddOwnerCommentAsync(BoardRig.Card, thread.Id, "And the braces could go.", CancellationToken.None);
        await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);
        JsonObject second = JsonNode.Parse(rig.Runner.Runs[1].Payload)!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((nothing.Mirrored, nothing.Outcome), Is.EqualTo((false, "not-run")));
            Assert.That(rig.Runner.Runs, Has.Count.EqualTo(2));
            Assert.That(second["comments"]!.AsArray().Select(comment => (string?)comment!["text"]), Is.EqualTo(new[] { "And the braces could go." }));
            Assert.That((string?)second["thread"]!["hostThread"], Is.EqualTo("https://example.test/sample-org/sample-repo/pullrequest/123#thread-900"));
        });
    }

    [Test]
    public async Task MirrorTargetAsync_SaysWhyAThreadCannotBeMirrored()
    {
        using BoardRig noAction = new(new PackBinding.Loaded(new PackManifest(Path.GetTempPath(), "sample", null, [], [], [], [], [])));
        using BoardRig noPack = new(PackBinding.None.Instance);
        using BoardRig noPullRequest = new();
        using BoardRig otherBranch = new();
        using BoardRig merged = new();
        using BoardRig notWatching = new(watching: false);
        await noAction.ReportPullRequestAsync();
        await noPack.ReportPullRequestAsync();
        await otherBranch.ReportPullRequestAsync("refs/heads/feature/other");
        await merged.ReportPullRequestAsync(status: PullRequestStatus.Merged);
        await notWatching.ReportPullRequestAsync();

        List<string?> reasons = [];

        foreach (BoardRig rig in new[] { noAction, noPack, noPullRequest, otherBranch, merged, notWatching })
        {
            BoardThread thread = await rig.ThreadAsync();
            BoardMirrorTarget target = await rig.Service.MirrorTargetAsync(BoardRig.Card, thread.Id, CancellationToken.None);
            BoardMirrorResult result = await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);

            Assert.That((target.CanMirror, result.Mirrored, result.Outcome, rig.Runner.Runs.Count), Is.EqualTo((false, false, "not-run", 0)));
            reasons.Add(target.Why);
        }

        const string none = "This card watches no active pull request from feature/sample in sample-repo.";

        Assert.That(reasons, Is.EqualTo(new[]
        {
            "The loaded pack declares no review.mirror-thread action.",
            "No pack is configured, so there is no review.mirror-thread action.",
            none, none, none, none,
        }));
    }

    [Test]
    public async Task MirroredComment_ComingBackFromTheHostAsTheOwnersIsNotDeliveredToTheSessionAgain()
    {
        using BoardRig rig = new();
        using ReviewService host = new(new ReviewThreadStore(ReviewThreadStore.FolderIn(rig.Folder)), rig.Ledger, rig.Mailbox, rig.Kinds, rig.Log,
            rig.Clock, rig.CardsRoot, ReviewDeliverFrom.Owner, TimeSpan.FromDays(14), rig.Feed.FindAsync, rig.Service.WasMirrored);
        await rig.ReportPullRequestAsync();
        await host.UpdateWatchersAsync(rig.Watches.Cards, await rig.Feed.RecordsAsync(CancellationToken.None), [BoardRig.Card], CancellationToken.None);
        BoardThread asked = await rig.ThreadAsync();
        BoardThread brief = await rig.ThreadAsync("Why?", 42, 43);
        rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await rig.Service.MirrorAsync(BoardRig.Card, asked.Id, CancellationToken.None);
        await rig.Service.MirrorAsync(BoardRig.Card, brief.Id, CancellationToken.None);

        PullRequestRef pullRequest = new(123, Pr.Url, Pr.Title, "refs/heads/" + BoardRig.Branch, "refs/heads/main");
        await host.AcceptAsync(new PullRequestThread(pullRequest, 900, PullRequestThreadStatus.Open, BoardRig.File, 41, Pr.Head,
            [new PullRequestComment(1, "Sample Owner", true, Pr.T0.AddMinutes(5), "  " + BoardRig.Ask.Replace(" loop ", "\n loop  ", StringComparison.Ordinal))]), CancellationToken.None);
        await host.AcceptAsync(new PullRequestThread(pullRequest, 901, PullRequestThreadStatus.Open, BoardRig.File, 43, Pr.Head,
            [new PullRequestComment(2, "Sample Owner", true, Pr.T0.AddMinutes(5), "Why?"),
             new PullRequestComment(3, "Sample Owner", true, Pr.T0.AddMinutes(6), "A new point made on the host itself.")]), CancellationToken.None);
        await host.UpdateWatchersAsync(rig.Watches.Cards, await rig.Feed.RecordsAsync(CancellationToken.None), [BoardRig.Card], CancellationToken.None);

        int sent = await host.DeliverAsync(CancellationToken.None);
        ReviewCardView view = (await host.ViewsAsync([BoardRig.Card], _ => ReviewQueue.None, CancellationToken.None)).Single();
        Dictionary<int, ReviewDelivery> deliveries = view.PullRequests.Single().Threads.SelectMany(thread => thread.Comments)
            .ToDictionary(comment => comment.Id, comment => comment.Delivery);

        Assert.Multiple(() =>
        {
            Assert.That(sent, Is.EqualTo(1), "only the comment made on the host itself");
            Assert.That(rig.Pending().Single().Text, Does.EndWith("A new point made on the host itself."));
            Assert.That(deliveries[1], Is.EqualTo(ReviewDelivery.MirroredFromBoard));
            Assert.That(deliveries[2], Is.EqualTo(ReviewDelivery.MirroredFromBoard), "a comment too short for a fingerprint is still recognised");
            Assert.That(ReviewCommentView.Word(deliveries[1]), Is.EqualTo("not delivered: mirrored from this card's board thread"));
            Assert.That(BoardHostLink.Find(rig.Store.Held(BoardRig.Card)!.Find(asked.Id)!, view), Is.EqualTo("host thread 900 on pull request 123"));
            Assert.That(BoardHostLink.Find(rig.Store.Held(BoardRig.Card)!.Find(brief.Id)!, view), Is.EqualTo("host thread 901 on pull request 123"));
        });
    }

    [Test]
    public async Task MirroredComment_IsRememberedInTheLedgerSoAnotherCardWatchingIsNotHandedItEither()
    {
        using BoardRig rig = new();
        await rig.ReportPullRequestAsync();
        BoardThread thread = await rig.ThreadAsync();

        await rig.Service.MirrorAsync(BoardRig.Card, thread.Id, CancellationToken.None);

        Assert.That(rig.Ledger.SenderOf(BoardRig.Ask, "card-two"), Is.EqualTo(BoardRig.Card));
    }
}
