using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Events;

/// <summary>
/// A pull request event from a real event source process to a live stand-in session, through the
/// real runner, ledger, router, mailbox and shipped hook. The source and the session are both
/// started with no window.
/// </summary>
[TestFixture]
[NonParallelizable]
[CancelAfter(180_000)]
public class EventsEndToEndTests
{
    private const string SessionId = "9c9c9c9c-1111-4222-8333-444455556666";

    private const string OtherCard = "second-card";

    private const string HeldTool = """{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""";

    private const string NoTools = """{"steps":[{"type":"turn","tools":[]}]}""";

    private StandInBoard _board = null!;
    private ScriptedSource _source = null!;
    private PullRequestFeed _feed = null!;
    private EventSourceHost _host = null!;
    private CardLog _log = null!;
    private int _played;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();
        _source = new ScriptedSource();
        _played = 0;

        foreach (MessageKindInfo kind in PullRequestFactRouter.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        ISystemClock clock = new SystemClock();
        CardWatchStore store = new(new CardDataStore(_board.Paths.CardsRoot));
        WatchBook book = new(store);

        _log = new CardLog(_board.Paths.CardsRoot);
        _feed = new PullRequestFeed(new PullRequestLedgerFile(PullRequestLedgerFile.PathIn(_board.Paths)), clock);
        _feed.Subscribe(new PullRequestFactRouter(book, store, _board.Mailbox, _board.Kinds, _log, clock).RouteAsync);
        _host = new EventSourceHost([_source.Source("scripted")], new PackProcessRunner(), _source.Options,
            () => book.WatchLine, _feed.AcceptAsync, clock);
        book.Changed += _host.WatchChanged;

        book.Replace(
        [
            new CardWatchInputs(StandInBoard.Card, null, [], [Pr.Url]),
            new CardWatchInputs(OtherCard, null, [], [Pr.Url]),
        ]);
        _host.Start();
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        _feed?.Dispose();
        _source?.Dispose();
        _board?.Dispose();
    }

    [Test]
    public async Task Merged_ReachesAWorkingSessionMidTurnExactlyOnceAndIsLoggedOnEveryWatchingCard()
    {
        Session.WriteScenario(HeldTool);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        PullRequestState merged = Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1);
        await PlayAsync(
            Pr.Line(Pr.State()),
            Pr.Line(merged),
            Pr.Line(merged with { AtUtc = Pr.T0.AddMinutes(2) }),
            Pr.Line(merged with { AtUtc = Pr.T0.AddMinutes(3), PullRequest = merged.PullRequest with { Url = Pr.CanonicalUrl } }));

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        SessionMessage copy = _board.Mailbox.Pending(OtherCard).Single();
        Session.SendRelease(SessionId);

        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the fact as hook context", line => (string?)line["kind"] == "hook-context");
        await Session.WaitForStatusAsync(SessionId, "idle");

        const string fact = "Pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4.";

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)context["text"], Is.EqualTo($"[board:{message.Id}] {fact}"), "the token comes first");
            Assert.That(Session.Received(SessionId).Count(line => (string?)line["kind"] == "hook-context"), Is.EqualTo(1));
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
            Assert.That(_board.Receipt(message)?.SessionId, Is.EqualTo(SessionId));
            Assert.That((copy.Text, copy.Kind), Is.EqualTo((fact, PullRequestFactRouter.MergedKind)));
            Assert.That(copy.Id, Is.Not.EqualTo(message.Id), "the second card has a message of its own");
            Assert.That(_board.Mailbox.Pending(OtherCard), Has.Count.EqualTo(1), "and it is still waiting for that card's session");
        });

        Assert.That(await LogAsync(StandInBoard.Card), Is.EqualTo(new[] { ("event", fact, Pr.Url) }));
        Assert.That(await LogAsync(OtherCard), Is.EqualTo(new[] { ("event", fact, Pr.Url) }));
        Assert.That((await _board.PumpUntilSeenAsync(SessionId, message)).SeenUtc, Is.Not.Null);
    }

    [Test]
    public async Task Merged_ReachesAnIdleSessionWithItsNextPrompt()
    {
        Session.WriteScenario(NoTools);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop");
        await Session.WaitForStatusAsync(SessionId, "idle");

        await PlayAsync(Pr.Line(Pr.State()), Pr.Line(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1)));

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Assert.That(Session.Received(SessionId).Any(line => (string?)line["kind"] == "hook-context"), Is.False,
            "an idle session is not interrupted for a fact");

        Session.SendPrompt(SessionId, "Carry on.");
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the fact as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Is.EqualTo(
                $"[board:{message.Id}] Pull request 123 \"Add the thing\" in repo sample-repo merged into main as 1a2b3c4."));
            Assert.That(Session.Received(SessionId).Count(line => (string?)line["kind"] == "hook-context"), Is.EqualTo(1));
            Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty);
        });
    }

    [Test]
    public async Task TargetMoved_ReachesAWorkingSessionMidTurn()
    {
        Session.WriteScenario(HeldTool);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        PullRequestCheck passed = Pr.Build("b1", PullRequestCheckState.Passed);
        await PlayAsync(
            Pr.Line(Pr.State(checks: passed)),
            Pr.Line(Pr.State(target: Pr.MovedTarget, minute: 1, checks: passed)),
            Pr.Line(Pr.State(target: Pr.MovedTarget, minute: 2, checks: passed)));

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Session.SendRelease(SessionId);
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the fact as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.That(message.Kind, Is.EqualTo(PullRequestFactRouter.TargetMovedKind));
        Assert.That((string?)context["text"], Is.EqualTo(
            $"[board:{message.Id}] The target branch main of pull request 123 \"Add the thing\" in repo sample-repo moved to 5d6e7f8; the pull request's last validation ran against an older target."));
    }

    [Test]
    public async Task HasConflicts_ReachesAWorkingSessionMidTurn()
    {
        Session.WriteScenario(HeldTool);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        await PlayAsync(
            Pr.Line(Pr.State(mergeStatus: PullRequestMergeStatus.Clean)),
            Pr.Line(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Unknown)),
            Pr.Line(Pr.State(minute: 2, mergeStatus: PullRequestMergeStatus.Conflicts)),
            Pr.Line(Pr.State(minute: 3, mergeStatus: PullRequestMergeStatus.Conflicts)));

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Session.SendRelease(SessionId);
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the fact as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.That(message.Kind, Is.EqualTo(PullRequestFactRouter.ChecksKind));
        Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
        Assert.That((string?)context["text"], Is.EqualTo(
            $"[board:{message.Id}] Pull request 123 \"Add the thing\" in repo sample-repo has conflicts with its target branch main; its current commit is 2222222."));
    }

    [Test]
    public async Task ChecksStale_ReachesAWorkingSessionMidTurnOnceTheSourceHasSaidItTwice()
    {
        Session.WriteScenario(HeldTool);
        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        PullRequestCheck passedOnOld = Pr.Build("b1", PullRequestCheckState.Passed, Pr.OldHead);
        await PlayAsync(Pr.Line(Pr.State(head: Pr.OldHead, checks: passedOnOld)), Pr.Line(Pr.State(head: Pr.Head, minute: 1, checks: passedOnOld)));
        Assert.That(_board.Mailbox.Pending(StandInBoard.Card), Is.Empty, "one poll showing an old pass is not yet believed");

        await PlayAsync(
            Pr.Line(Pr.State(head: Pr.Head, minute: 2, checks: passedOnOld)),
            Pr.Line(Pr.State(head: Pr.Head, minute: 3, checks: passedOnOld)));

        SessionMessage message = _board.Mailbox.Pending(StandInBoard.Card).Single();
        Session.SendRelease(SessionId);
        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the fact as hook context", line => (string?)line["kind"] == "hook-context");

        Assert.That(message.Kind, Is.EqualTo(PullRequestFactRouter.ChecksKind));
        Assert.That((string?)context["text"], Is.EqualTo(
            $"[board:{message.Id}] Checks on pull request 123 \"Add the thing\" in repo sample-repo show passed but ran against 1111111, not its current commit 2222222."));
    }

    /// <summary>
    /// Has the source play these lines and waits until every one of them has been through the feed:
    /// the source ends each batch with a status line of its own, which the runner shows only after
    /// the lines before it were handled.
    /// </summary>
    private async Task PlayAsync(params string[] lines)
    {
        string marker = $"Played batch {++_played}.";

        _source.Play([.. lines, Pr.Status("ok", marker)]);

        await ScriptedSource.UntilAsync($"the source to have played batch {_played}", () => _host.Statuses[0].Message == marker);

        Assert.That(_host.Statuses[0].SkippedLines, Is.Zero);
    }

    private async Task<List<(string Kind, string Text, string? Reference)>> LogAsync(string card)
    {
        List<(string Kind, string Text, string? Reference)> entries = [];

        await foreach (CardLogEntry entry in _log.ReadAsync(card, CancellationToken.None))
        {
            entries.Add((entry.Kind, entry.Text, entry.Reference));
        }

        return entries;
    }
}
