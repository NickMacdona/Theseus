using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;

namespace Theseus.Tests.Events;

[TestFixture]
public class WatchListTests
{
    private string _folder = null!;
    private CardDataStore _data = null!;
    private CardWatchStore _store = null!;
    private WatchBook _book = null!;
    private int _resolutions;

    [SetUp]
    public void SetUp()
    {
        _folder = Pr.TempFolder("watch");
        _data = new CardDataStore(_folder);
        _store = new CardWatchStore(_data);
        _book = new WatchBook(_store);
        _resolutions = 0;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public async Task RefreshAsync_RebuildsTheListOncePerSnapshotAndAgainForTheNext()
    {
        using CardWatchList watches = new(_store, _book, Builder());
        Workstream[] first = [Card("card-one", "Fix PR 123.")];

        await watches.RefreshAsync(first, CancellationToken.None);
        await watches.RefreshAsync(first, CancellationToken.None);
        int afterOneSnapshot = _resolutions;
        await watches.RefreshAsync([Card("card-one", "Fix PR 124.")], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(afterOneSnapshot, Is.EqualTo(1));
            Assert.That(watches.Find("card-one")!.PullRequests, Is.EqualTo(new[] { "https://example.test/sample-org/sample-repo/pullrequest/124" }));
            Assert.That(watches.Cards, Is.SameAs(_book.Cards));
        });
    }

    [Test]
    public async Task WatchAsync_IsInTheListAtOnceAndSurvivesARefreshUntilItIsUnwatched()
    {
        using CardWatchList watches = new(_store, _book, Builder());
        Workstream[] cards = [Card("card-one", "No pull request here.")];
        await watches.RefreshAsync(cards, CancellationToken.None);

        bool added = await watches.WatchAsync("card-one", Pr.Url, CancellationToken.None);
        bool again = await watches.WatchAsync("card-one", Pr.Url + "/", CancellationToken.None);
        IReadOnlyList<string>? atOnce = watches.Find("card-one")?.PullRequests;
        await watches.RefreshAsync([.. cards], CancellationToken.None);
        IReadOnlyList<string>? afterRefresh = watches.Find("card-one")?.PullRequests;
        bool removed = await watches.UnwatchAsync("card-one", Pr.Url, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((added, again, removed), Is.EqualTo((true, false, true)));
            Assert.That(atOnce, Is.EqualTo(new[] { Pr.Url }));
            Assert.That(afterRefresh, Is.EqualTo(new[] { Pr.Url }));
            Assert.That(watches.Find("card-one"), Is.Null);
        });
    }

    [Test]
    public async Task BuildAsync_WithoutAStreamSectionWatchesOnlyThePullRequestsThePromptMentions()
    {
        IReadOnlyList<CardWatchInputs> inputs = await Builder().BuildAsync([Card("card-one", "Fix PR 123 and PR 124.")], CancellationToken.None);

        Assert.That(inputs, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(inputs[0].Card, Is.EqualTo("card-one"));
            Assert.That(inputs[0].Branch, Is.Null);
            Assert.That(inputs[0].Repos, Is.Empty);
            Assert.That(inputs[0].PromptPullRequests, Is.EqualTo(new[]
            {
                "https://example.test/sample-org/sample-repo/pullrequest/123",
                "https://example.test/sample-org/sample-repo/pullrequest/124",
            }));
        });
    }

    [Test]
    public async Task BuildAsync_AddsTheBranchAndReposAStreamSectionHolds()
    {
        await _data.WriteAsync("card-one", WatchListBuilder.StreamSection, new
        {
            branch = "refs/heads/feature/sample",
            repos = new object[]
            {
                new { name = "sample-repo", remoteUrl = "https://example.test/sample-org/sample-repo", worktree = @"<root>\sample-repo" },
                new { name = "other-repo", remoteUrl = "https://example.test/sample-org/other-repo", worktree = @"<root>\other-repo" },
                new { name = "half-written" },
            },
        }, CancellationToken.None);

        IReadOnlyList<CardWatchInputs> inputs = await Builder().BuildAsync([Card("card-one", "No mentions.")], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(inputs[0].Branch, Is.EqualTo("feature/sample"));
            Assert.That(inputs[0].Repos, Is.EqualTo(new[]
            {
                new WatchedRepo("sample-repo", "https://example.test/sample-org/sample-repo"),
                new WatchedRepo("other-repo", "https://example.test/sample-org/other-repo"),
            }), "a repo without a remote cannot be watched and is left out");
            Assert.That(inputs[0].PromptPullRequests, Is.Empty);
        });
    }

    [Test]
    public async Task BuildAsync_LeavesOutArchivedCards()
    {
        IReadOnlyList<CardWatchInputs> inputs = await Builder().BuildAsync(
            [Card("card-one", "PR 123"), Card("card-two", "PR 124") with { IsArchived = true }], CancellationToken.None);

        Assert.That(inputs.Select(input => input.Card), Is.EqualTo(new[] { "card-one" }));
    }

    [Test]
    public async Task BuildAsync_ResolvesACardAgainOnlyWhenItsPromptOrDirectoriesChange()
    {
        WatchListBuilder builder = Builder();

        await builder.BuildAsync([Card("card-one", "PR 123")], CancellationToken.None);
        await builder.BuildAsync([Card("card-one", "PR 123")], CancellationToken.None);
        Assert.That(_resolutions, Is.EqualTo(1));

        IReadOnlyList<CardWatchInputs> inputs = await builder.BuildAsync([Card("card-one", "PR 123 and now PR 200")], CancellationToken.None);

        Assert.That(_resolutions, Is.EqualTo(2));
        Assert.That(inputs[0].PromptPullRequests, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task BuildAsync_AsksAgainForACardWhoseMentionCouldNotBeAddressedYet()
    {
        WatchListBuilder builder = new(_ =>
        {
            _resolutions++;

            return [new PullRequestLink(123, null)];
        }, _data, _store);

        IReadOnlyList<CardWatchInputs> first = await builder.BuildAsync([Card("card-one", "PR 123")], CancellationToken.None);
        await builder.BuildAsync([Card("card-one", "PR 123")], CancellationToken.None);

        Assert.That(first[0].PromptPullRequests, Is.Empty);
        Assert.That(_resolutions, Is.EqualTo(2));
    }

    [Test]
    public void WatchLine_IsAnEmptyListBeforeAnyCardWatchesAnything()
    {
        Assert.That(_book.WatchLine, Is.EqualTo("""{"type":"watch","cards":[]}"""));
    }

    [Test]
    public async Task WatchLine_ListsEachWatchingCardWithItsBranchReposAndPullRequests()
    {
        await _store.WatchAsync("card-one", "https://example.test/sample-org/sample-repo/pullrequest/200/", CancellationToken.None);

        _book.Replace(
        [
            new CardWatchInputs("card-two", null, [], []),
            new CardWatchInputs("card-one", "feature/sample", [new WatchedRepo("sample-repo", "https://example.test/sample-org/sample-repo")],
                [Pr.Url]),
        ]);

        Assert.That(_book.WatchLine, Is.EqualTo(
            """{"type":"watch","cards":[{"card":"card-one","branch":"feature/sample","repos":[{"name":"sample-repo","remoteUrl":"https://example.test/sample-org/sample-repo"}],"pullRequests":["https://example.test/sample-org/sample-repo/pullrequest/123","https://example.test/sample-org/sample-repo/pullrequest/200"]}]}"""));
    }

    [Test]
    public void Replace_RaisesChangedOnlyWhenTheLineDiffers()
    {
        int changes = 0;
        _book.Changed += () => changes++;
        CardWatchInputs card = new("card-one", null, [], [Pr.Url]);

        _book.Replace([card]);
        _book.Replace([card]);
        _book.Replace([new CardWatchInputs("card-one", null, [], [Pr.Url])]);
        Assert.That(changes, Is.EqualTo(1));

        _book.Replace([card, new CardWatchInputs("card-two", "feature/other", [], [])]);

        Assert.That(changes, Is.EqualTo(2));
    }

    [Test]
    public async Task Registered_AddsWhatASessionRegisteredWithoutWaitingForARefresh()
    {
        int changes = 0;
        _book.Replace([new CardWatchInputs("card-one", null, [], [Pr.Url])]);
        _book.Changed += () => changes++;

        await _store.WatchAsync("card-one", "https://example.test/pr/9", CancellationToken.None);
        _book.Registered("card-one");
        await _store.WatchAsync("card-new", "https://example.test/pr/10", CancellationToken.None);
        _book.Registered("card-new");

        Assert.That(changes, Is.EqualTo(2));
        Assert.That(_book.Find("card-one")!.PullRequests, Is.EqualTo(new[] { Pr.Url, "https://example.test/pr/9" }));
        Assert.That(_book.Find("card-new")!.PullRequests, Is.EqualTo(new[] { "https://example.test/pr/10" }));
    }

    [Test]
    public void CardsWatching_FindsACardByEitherAddressOfThePullRequestWhateverItsCase()
    {
        PullRequestLedger ledger = new();
        ledger.Apply(Pr.State(url: Pr.Url));
        PullRequestRecord record = ledger.Apply(Pr.State(url: Pr.CanonicalUrl, minute: 1)).Record;
        _book.Replace(
        [
            new CardWatchInputs("by-watched-address", null, [], [Pr.Url.ToUpperInvariant()]),
            new CardWatchInputs("by-host-address", null, [], [Pr.CanonicalUrl + "/"]),
            new CardWatchInputs("another", null, [], ["https://example.test/sample-org/sample-repo/pullrequest/999"]),
        ]);

        Assert.That(_book.CardsWatching(record), Is.EquivalentTo(new[] { "by-watched-address", "by-host-address" }));
    }

    [Test]
    public void CardsWatching_FindsACardByItsBranchInOneOfItsRepos()
    {
        PullRequestRecord record = new PullRequestLedger().Apply(Pr.State(sourceBranch: "refs/heads/feature/sample")).Record;
        WatchedRepo sample = new("Sample-Repo", "https://example.test/sample-org/sample-repo");
        WatchedRepo other = new("other-repo", "https://example.test/sample-org/other-repo");
        _book.Replace(
        [
            new CardWatchInputs("same-branch-and-repo", "feature/sample", [sample, other], []),
            new CardWatchInputs("same-branch-other-repo", "feature/sample", [other], []),
            new CardWatchInputs("other-branch", "feature/else", [sample], []),
        ]);

        Assert.That(_book.CardsWatching(record), Is.EqualTo(new[] { "same-branch-and-repo" }));
    }

    [Test]
    public async Task Retain_ForgetsACardNoLongerOnTheBoardSoItIsReadAfreshIfItReturns()
    {
        await _store.WatchAsync("card-one", Pr.Url, CancellationToken.None);
        Directory.Delete(Path.Combine(_folder, "card-one"), recursive: true);

        _store.Retain([]);

        Assert.That((await _store.GetAsync("card-one", CancellationToken.None)).Watched, Is.Empty);
    }

    private WatchListBuilder Builder() => new(card =>
    {
        _resolutions++;

        return [.. PullRequestExtractor.Extract(card.Prompt).Select(number =>
            new PullRequestLink(number, $"https://example.test/sample-org/sample-repo/pullrequest/{number}"))];
    }, _data, _store);

    private static Workstream Card(string key, string prompt) =>
        new(key, key, "#208DD7", false, @"<root>\sample-repo", [], prompt, 0, "Doing", false, false, false, null, [], null, Pr.T0);
}
