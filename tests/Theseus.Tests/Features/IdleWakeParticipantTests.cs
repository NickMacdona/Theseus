using Theseus.App.Features.Delivery;
using Theseus.App.Services;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.Tests.Features;

/// <summary>
/// Which idle sessions are woken, and that each waiting message is tried once. The keystroke itself
/// is a delegate here: typing into a terminal tab cannot be exercised unattended.
/// </summary>
[TestFixture]
public class IdleWakeParticipantTests
{
    private const string Card = "contact-forms";
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private const string OtherSessionId = "99999999-2222-3333-4444-555555555555";
    private const string Urgent = "sample.urgent";
    private const string Note = "sample.note";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private MessageKinds _kinds = null!;
    private FileSessionMailbox _mailbox = null!;
    private List<LiveSession> _nudged = null!;
    private NudgeOutcome _outcome;
    private TimeSpan _sinceUserInput;
    private IdleWakeParticipant _participant = null!;
    private RecordingSurface _surface = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-idlewake-{Guid.NewGuid():N}");
        _kinds = new MessageKinds();
        _kinds.Register(new MessageKindInfo(Urgent, MessageUrgency.Interrupt, DeliverMidTurn: true));
        _kinds.Register(new MessageKindInfo(Note, MessageUrgency.Normal, DeliverMidTurn: true));
        _mailbox = new FileSessionMailbox(_root, _kinds);
        _nudged = [];
        _outcome = NudgeOutcome.Sent;
        _sinceUserInput = TimeSpan.FromMinutes(1);
        _surface = new RecordingSurface();
        _participant = new IdleWakeParticipant(_mailbox, () => _sinceUserInput, session =>
        {
            _nudged.Add(session);

            return _outcome;
        }, TimeSpan.FromSeconds(5));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task GatherAsync_WakesAnIdleSessionThatHasAnInterruptWaiting()
    {
        await Enqueue(Urgent);

        await Refresh(Snapshot(Session()));

        Assert.That(_nudged.Select(session => session.Pid), Is.EqualTo(new[] { 4242 }));
        Assert.That(_surface.Notices, Is.Empty);
    }

    [Test]
    public async Task GatherAsync_TriesEachMessageOnlyOnceHoweverManyRefreshesFollow()
    {
        await Enqueue(Urgent);

        await Refresh(Snapshot(Session()));
        await Refresh(Snapshot(Session()));
        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Has.Count.EqualTo(1), "a keystroke repeated on every refresh would type into whatever the user is doing");
    }

    [Test]
    public async Task GatherAsync_WakesAgainForAnInterruptThatArrivesLater()
    {
        await Enqueue(Urgent);
        await Refresh(Snapshot(Session()));

        await Enqueue(Urgent, created: Now.AddSeconds(1));
        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task GatherAsync_TypesOnceForSeveralInterruptsWaitingOnOneSession()
    {
        await Enqueue(Urgent);
        await Enqueue(Urgent, created: Now.AddSeconds(1));

        await Refresh(Snapshot(Session()));
        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task GatherAsync_SaysSoWhenTheKeystrokeDidNotLandAndDoesNotTryAgain()
    {
        _outcome = NudgeOutcome.TabNotConfirmed;
        await Enqueue(Urgent);

        await Refresh(Snapshot(Session()));
        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Has.Count.EqualTo(1));
        Assert.That(_surface.Notices.Single(), Does.Contain(Card).And.Contain(nameof(NudgeOutcome.TabNotConfirmed)));
    }

    [Test]
    public async Task GatherAsync_LeavesAMessageOfNormalUrgencyQueued()
    {
        await Enqueue(Note);

        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Is.Empty);
    }

    [TestCase("waiting")]
    [TestCase("busy")]
    public async Task GatherAsync_NeverTypesIntoASessionThatIsNotIdle(string status)
    {
        await Enqueue(Urgent);

        await Refresh(Snapshot(Session(status: status)));

        Assert.That(_nudged, Is.Empty);
    }

    [Test]
    public async Task GatherAsync_WaitsUntilTheSessionHasBeenIdleLongEnoughAndThenWakesIt()
    {
        await Enqueue(Urgent);

        await Refresh(Snapshot(Session(idleFor: TimeSpan.FromSeconds(5))));
        Assert.That(_nudged, Is.Empty);

        await Refresh(Snapshot(Session(idleFor: TimeSpan.FromSeconds(25))));
        Assert.That(_nudged, Has.Count.EqualTo(1), "a message that was not due is not recorded as tried");
    }

    [Test]
    public async Task GatherAsync_WaitsWhileTheUserIsTyping()
    {
        _sinceUserInput = TimeSpan.FromSeconds(1);
        await Enqueue(Urgent);

        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Is.Empty);
    }

    [Test]
    public async Task GatherAsync_DoesNothingForACardWhoseSessionIsNotRunning()
    {
        await Enqueue(Urgent);

        await Refresh(new BoardSnapshot([Workstream()], [], Now));

        Assert.That(_nudged, Is.Empty);
    }

    [Test]
    public async Task GatherAsync_LeavesAStopToTheStopRoute()
    {
        await _mailbox.EnqueueAsync(new SessionMessage(SessionMessage.NewId(), Card, SessionId, MessageKinds.Stop,
            "Write a handoff and stop.", Now, Now.AddHours(4), MessageUrgency.Interrupt, null), CancellationToken.None);

        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Is.Empty, "stopping nudges its own request; a second marker would be a second prompt");
    }

    [Test]
    public async Task GatherAsync_IgnoresAnInterruptAddressedToAnotherSessionOrAlreadyExpired()
    {
        await Enqueue(Urgent, sessionId: OtherSessionId);
        await Enqueue(Urgent, created: Now.AddHours(-2), expires: Now.AddHours(-1));

        await Refresh(Snapshot(Session()));

        Assert.That(_nudged, Is.Empty);
    }

    private async Task Refresh(BoardSnapshot snapshot) =>
        (await _participant.GatherAsync(snapshot, CancellationToken.None))(_surface);

    private Task Enqueue(string kind, string? sessionId = null, DateTimeOffset? created = null, DateTimeOffset? expires = null) =>
        _mailbox.EnqueueAsync(new SessionMessage(SessionMessage.NewId(), Card, sessionId, kind, "Something happened.",
            created ?? Now.AddMinutes(-1), expires, _kinds.Require(kind).DefaultUrgency, null), CancellationToken.None);

    private static BoardSnapshot Snapshot(LiveSession session) => new([Workstream()], [session], Now);

    private static LiveSession Session(string status = "idle", TimeSpan? idleFor = null) =>
        new(4242, SessionId, @"C:\work\repo", "Contact forms", status, "cli", Now.AddHours(-1), Now,
            Now - (idleFor ?? TimeSpan.FromSeconds(30)));

    private static Workstream Workstream() =>
        new(Card, "Contact forms", "#208DD7", false, @"C:\work\repo", [], "Carry on.", 0, "Doing", false, false, false,
            SessionId, [], null, Now);

    private sealed class RecordingSurface : IBoardSurface
    {
        public List<string> Notices { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet)
        {
        }

        public void ClearFacet(string cardKey, string slot)
        {
        }

        public void Notice(string text) => Notices.Add(text);
    }
}
