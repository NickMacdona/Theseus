using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Events;

/// <summary>
/// A fact that went away and became true again on the same commit, through the real feed, ledger
/// file, router, card store and mailbox, with the board restarted between steps or not.
/// </summary>
[TestFixture]
public class RecurringFactTests
{
    private const string Card = "card-one";

    private const string Passed = "Checks on pull request 123 \"Add the thing\" in repo sample-repo passed on its current commit 2222222.";

    private const string Failed = "Checks on pull request 123 \"Add the thing\" in repo sample-repo failed on its current commit 2222222: build b1.";

    private const string Expired = "Checks on pull request 123 \"Add the thing\" in repo sample-repo have expired: build b1. Its current commit is 2222222.";

    private const string Conflicts = "Pull request 123 \"Add the thing\" in repo sample-repo has conflicts with its target branch main; its current commit is 2222222.";

    private const string Cleared = "Pull request 123 \"Add the thing\" in repo sample-repo no longer has conflicts with its target branch main; its current commit is 2222222.";

    private string _folder = null!;
    private string _ledgerPath = null!;
    private MessageKinds _kinds = null!;
    private FileSessionMailbox _mailbox = null!;
    private CardLog _log = null!;
    private PullRequestFeed _feed = null!;
    private Pr.Clock _clock = null!;
    private int _minute;

    [SetUp]
    public void SetUp()
    {
        _folder = Pr.TempFolder("recurring");
        _ledgerPath = Path.Combine(_folder, "events", "pull-requests.json");
        _kinds = new MessageKinds();

        foreach (MessageKindInfo kind in PullRequestFactRouter.Kinds)
        {
            _kinds.Register(kind);
        }

        _mailbox = new FileSessionMailbox(Path.Combine(_folder, "mailbox"), _kinds);
        _log = new CardLog(Path.Combine(_folder, "cards"));
        _minute = 0;
        _clock = new Pr.Clock();
        Start();
    }

    [TearDown]
    public void TearDown()
    {
        _feed.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AcceptAsync_PassExpireAndPassAgainOnOneCommitSendsEachPassOnce(bool restartBetween)
    {
        await StepsAsync(restartBetween,
            Build(PullRequestCheckState.Pending),
            Build(PullRequestCheckState.Passed),
            Build(PullRequestCheckState.Expired),
            Build(PullRequestCheckState.Pending),
            Build(PullRequestCheckState.Passed));

        Assert.That(Sent(), Is.EqualTo(new[] { Passed, Expired, Passed }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AcceptAsync_FailPassAndFailAgainOnOneCommitSendsEachOnce(bool restartBetween)
    {
        await StepsAsync(restartBetween,
            Build(PullRequestCheckState.Pending),
            Build(PullRequestCheckState.Failed),
            Build(PullRequestCheckState.Passed),
            Build(PullRequestCheckState.Failed));

        Assert.That(Sent(), Is.EqualTo(new[] { Failed, Passed, Failed }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AcceptAsync_ConflictsClearAndConflictsAgainSendsEachOnce(bool restartBetween)
    {
        await StepsAsync(restartBetween,
            Merge(PullRequestMergeStatus.Clean),
            Merge(PullRequestMergeStatus.Conflicts),
            Merge(PullRequestMergeStatus.Clean),
            Merge(PullRequestMergeStatus.Conflicts));

        Assert.That(Sent(), Is.EqualTo(new[] { Conflicts, Cleared, Conflicts }));
    }

    [Test]
    public async Task AcceptAsync_TheSameSnapshotTwiceAndAfterARestartSendsNothingNew()
    {
        await StepsAsync(false, Build(PullRequestCheckState.Pending), Build(PullRequestCheckState.Passed));
        PullRequestState last = Build(PullRequestCheckState.Passed);

        await AcceptAsync(last);
        Start();
        await AcceptAsync(last);

        Assert.That(Sent(), Is.EqualTo(new[] { Passed }));
    }

    [Test]
    public async Task AcceptAsync_ARestartThatLostTheLedgerWriteResendsNothingAndLosesNothing()
    {
        await StepsAsync(false, Build(PullRequestCheckState.Pending), Build(PullRequestCheckState.Passed), Build(PullRequestCheckState.Expired));
        string beforeTheRerun = await File.ReadAllTextAsync(_ledgerPath);
        PullRequestState rerunPassed = Build(PullRequestCheckState.Passed);

        await AcceptAsync(Build(PullRequestCheckState.Pending));
        await AcceptAsync(rerunPassed);
        _feed.Dispose();
        await File.WriteAllTextAsync(_ledgerPath, beforeTheRerun);
        Start();
        await AcceptAsync(Build(PullRequestCheckState.Pending));
        await AcceptAsync(rerunPassed with { AtUtc = Pr.T0.AddMinutes(++_minute) });
        await AcceptAsync(Build(PullRequestCheckState.Failed));

        Assert.That(Sent(), Is.EqualTo(new[] { Passed, Expired, Passed, Failed }),
            "the card's sent keys and the ledger read back agree: the pass is not sent twice, the failure after it is sent");
    }

    [Test]
    public async Task AcceptAsync_APassAgainstAnotherCommitIsStillBelievedOnlyOnItsSecondSighting()
    {
        PullRequestCheck passedOnOld = Pr.Build("b1", PullRequestCheckState.Passed, Pr.OldHead);

        await AcceptAsync(Pr.State(head: Pr.OldHead, checks: passedOnOld));
        await AcceptAsync(Pr.State(head: Pr.Head, minute: ++_minute, checks: passedOnOld));
        IReadOnlyList<string> afterOne = Sent();
        await AcceptAsync(Pr.State(head: Pr.Head, minute: ++_minute, checks: passedOnOld));
        await AcceptAsync(Pr.State(head: Pr.Head, minute: ++_minute, checks: passedOnOld));

        Assert.That(afterOne, Is.Empty);
        Assert.That(Sent(), Has.Count.EqualTo(1));
    }

    private void Start()
    {
        CardWatchStore store = new(new CardDataStore(Path.Combine(_folder, "cards")));
        WatchBook book = new(store);

        book.Replace([new CardWatchInputs(Card, null, [], [Pr.Url])]);
        _feed = new PullRequestFeed(new PullRequestLedgerFile(_ledgerPath), _clock);
        _feed.Subscribe(new PullRequestFactRouter(book, store, _mailbox, _kinds, _log, _clock).RouteAsync);
    }

    private async Task StepsAsync(bool restartBetween, params PullRequestState[] states)
    {
        foreach (PullRequestState state in states)
        {
            await AcceptAsync(state);

            if (restartBetween)
            {
                _feed.Dispose();
                Start();
                await AcceptAsync(state with { AtUtc = state.AtUtc.AddSeconds(30) });
            }
        }
    }

    private Task AcceptAsync(PullRequestState state)
    {
        // The mailbox lists messages in the order of their times, so each step is a moment later.
        _clock.UtcNow = _clock.UtcNow.AddSeconds(1);

        return _feed.AcceptAsync(new EventLine.State(state), CancellationToken.None);
    }

    private PullRequestState Build(PullRequestCheckState state) => Pr.State(minute: ++_minute, checks: Pr.Build("b1", state));

    private PullRequestState Merge(PullRequestMergeStatus status) => Pr.State(minute: ++_minute, mergeStatus: status);

    private IReadOnlyList<string> Sent() => [.. _mailbox.Pending(Card).Select(message => message.Text)];
}
