using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Events;

[TestFixture]
public class PullRequestFactRouterTests
{
    private string _folder = null!;
    private MessageKinds _kinds = null!;
    private FileSessionMailbox _mailbox = null!;
    private CardLog _log = null!;
    private WatchBook _book = null!;
    private PullRequestFactRouter _router = null!;
    private PullRequestLedger _ledger = null!;
    private Pr.Clock _clock = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Pr.TempFolder("router");
        _kinds = new MessageKinds();

        foreach (MessageKindInfo kind in PullRequestFactRouter.Kinds)
        {
            _kinds.Register(kind);
        }

        _mailbox = new FileSessionMailbox(Path.Combine(_folder, "mailbox"), _kinds);
        _log = new CardLog(Path.Combine(_folder, "cards"));
        _clock = new Pr.Clock();
        _ledger = new PullRequestLedger();
        _ledger.Apply(Pr.State());
        Start();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Kinds_AreOfNormalUrgencyAndMayArriveMidTurn()
    {
        Assert.That(PullRequestFactRouter.Kinds.Select(kind => kind.Kind), Is.EqualTo(new[]
        {
            "events.pr-merged", "events.pr-abandoned", "events.target-moved", "events.checks",
        }));
        Assert.That(PullRequestFactRouter.Kinds.Select(kind => (kind.DefaultUrgency, kind.DeliverMidTurn, kind.BlocksTurnEnd)),
            Is.All.EqualTo((MessageUrgency.Normal, true, false)));
    }

    [Test]
    public async Task RouteAsync_SendsEveryCardWatchingThePullRequestItsOwnMessage()
    {
        Watch("card-one", "card-two");

        await _router.RouteAsync(Merged(), CancellationToken.None);

        SessionMessage one = _mailbox.Pending("card-one").Single();
        SessionMessage two = _mailbox.Pending("card-two").Single();

        Assert.Multiple(() =>
        {
            Assert.That(one.Text, Is.EqualTo("Pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4."));
            Assert.That(two.Text, Is.EqualTo(one.Text));
            Assert.That(two.Id, Is.Not.EqualTo(one.Id));
            Assert.That((one.Kind, one.Urgency, one.SessionId, one.Pointer),
                Is.EqualTo((PullRequestFactRouter.MergedKind, MessageUrgency.Normal, (string?)null, (string?)null)));
            Assert.That(one.ExpiresUtc, Is.EqualTo(Pr.T0 + PullRequestFactRouter.Lifetime));
        });
    }

    [Test]
    public async Task RouteAsync_SendsNothingToACardThatDoesNotWatchThePullRequest()
    {
        _book.Replace(
        [
            new CardWatchInputs("card-one", null, [], [Pr.Url]),
            new CardWatchInputs("card-two", null, [], ["https://example.test/sample-org/sample-repo/pullrequest/999"]),
        ]);

        await _router.RouteAsync(Merged(), CancellationToken.None);

        Assert.That(_mailbox.Pending("card-two"), Is.Empty);
        Assert.That(_mailbox.Pending("card-one"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RouteAsync_NeverSendsACardTheSameFactAboutTheSameCommitTwice()
    {
        Watch("card-one");
        PullRequestFact merged = Merged();

        await _router.RouteAsync(merged, CancellationToken.None);
        await _router.RouteAsync(merged, CancellationToken.None);

        Assert.That(_mailbox.Pending("card-one"), Has.Count.EqualTo(1));
        Assert.That(await Log("card-one"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RouteAsync_SendsTheSameKindOfFactAgainForAnotherCommit()
    {
        Watch("card-one");
        PullRequestFact moved = _ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1)).Facts.Single();
        PullRequestFact movedAgain = _ledger.Apply(Pr.State(target: Pr.Merge, minute: 2)).Facts.Single();

        await _router.RouteAsync(moved, CancellationToken.None);
        _clock.UtcNow = Pr.T0.AddMinutes(1);
        await _router.RouteAsync(movedAgain, CancellationToken.None);

        Assert.That(_mailbox.Pending("card-one").Select(message => message.Text), Is.EqualTo(new[]
        {
            "The target branch main of pull request 123 \"Add the thing\" in repo sample-repo moved to 5d6e7f8.",
            "The target branch main of pull request 123 \"Add the thing\" in repo sample-repo moved to 1a2b3c4.",
        }));
    }

    [Test]
    public async Task RouteAsync_DoesNotSendAgainAfterARestart()
    {
        Watch("card-one");
        PullRequestFact merged = Merged();
        await _router.RouteAsync(merged, CancellationToken.None);

        Start();
        Watch("card-one", "card-two");
        await _router.RouteAsync(merged, CancellationToken.None);

        Assert.That(_mailbox.Pending("card-one"), Has.Count.EqualTo(1));
        Assert.That(_mailbox.Pending("card-two"), Has.Count.EqualTo(1), "a card that was not sent it before still is");
    }

    [Test]
    public async Task RouteAsync_AppendsACardLogEntryThatRefersToThePullRequest()
    {
        Watch("card-one");
        _clock.UtcNow = Pr.T0.AddMinutes(7);

        await _router.RouteAsync(Merged(), CancellationToken.None);

        Assert.That(await Log("card-one"), Is.EqualTo(new[]
        {
            new CardLogEntry(Pr.T0.AddMinutes(7), "event",
                "Pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4.", null, Pr.Url),
        }));
    }

    [Test]
    public async Task RouteAsync_UsesTheChecksKindForEveryChecksFact()
    {
        Watch("card-one");
        PullRequestFact failed = _ledger.Apply(Pr.State(minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Failed))).Facts.Single();
        PullRequestFact passed = _ledger.Apply(Pr.State(minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Passed))).Facts.Single();
        PullRequestFact stale = _ledger.Apply(Pr.State(minute: 3, checks: Pr.Build("b1", PullRequestCheckState.Expired))).Facts.Single();

        await _router.RouteAsync(failed, CancellationToken.None);
        await _router.RouteAsync(passed, CancellationToken.None);
        await _router.RouteAsync(stale, CancellationToken.None);

        Assert.That(_mailbox.Pending("card-one").Select(message => message.Kind), Is.All.EqualTo(PullRequestFactRouter.ChecksKind));
        Assert.That(_mailbox.Pending("card-one"), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task RouteAsync_SendsConflictsAsAChecksMessageLikeAFailure()
    {
        Watch("card-one");
        PullRequestFact conflicts = _ledger.Apply(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Conflicts)).Facts.Single();

        await _router.RouteAsync(conflicts, CancellationToken.None);

        SessionMessage message = _mailbox.Pending("card-one").Single();
        MessageKindInfo info = PullRequestFactRouter.Kinds.Single(kind => kind.Kind == message.Kind);

        Assert.That(message.Kind, Is.EqualTo(PullRequestFactRouter.KindFor(PullRequestFactKind.ChecksFailed)));
        Assert.That((message.Urgency, info.DeliverMidTurn), Is.EqualTo((MessageUrgency.Normal, true)));
    }

    private void Start()
    {
        CardWatchStore store = new(new CardDataStore(Path.Combine(_folder, "cards")));

        _book = new WatchBook(store);
        _router = new PullRequestFactRouter(_book, store, _mailbox, _kinds, _log, _clock);
    }

    private void Watch(params string[] cards) =>
        _book.Replace([.. cards.Select(card => new CardWatchInputs(card, null, [], [Pr.Url]))]);

    private PullRequestFact Merged() =>
        _ledger.Apply(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1)).Facts.Single();

    private async Task<List<CardLogEntry>> Log(string card)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(card, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }
}
