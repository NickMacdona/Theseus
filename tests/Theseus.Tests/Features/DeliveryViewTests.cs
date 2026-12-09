using Theseus.App.Features.Delivery;
using Theseus.App.Services;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Tests.Views;

namespace Theseus.Tests.Features;

/// <summary>
/// The owner's view of the mailbox: the badge, the list of messages and the two actions, over a fake
/// mailbox. The keystroke that wakes a session is a delegate here: typing into a terminal tab cannot
/// be exercised unattended.
/// </summary>
[TestFixture]
public class DeliveryViewTests
{
    private const string Card = "card-a";
    private const string OtherCard = "card-b";
    private const string SessionId = "aaaaaaaa-1111-4222-8333-444455556666";

    private static readonly DateTimeOffset Now = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private FakeMailbox _mailbox = null!;
    private DeliveryLedger _ledger = null!;
    private WakeAttempts _attempts = null!;
    private List<LiveSession> _nudged = null!;
    private DeliveryActions _actions = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-deliveryview-{Guid.NewGuid():N}");
        _mailbox = new FakeMailbox();
        _ledger = new DeliveryLedger(_mailbox);
        _attempts = new WakeAttempts();
        _nudged = [];
        _actions = new DeliveryActions(_mailbox, _attempts, session =>
        {
            _nudged.Add(session);

            return NudgeOutcome.Sent;
        }, () => Now.AddMinutes(30));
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
    public void Badge_SaysHowManyAreUndeliveredAndIsEqualWhenTheCountIsUnchanged()
    {
        UndeliveredBadge before = new(3);
        UndeliveredBadge after = new(3);

        Assert.Multiple(() =>
        {
            Assert.That(after.Text, Is.EqualTo("3 undelivered"));
            Assert.That(after, Is.EqualTo(before), "an unchanged badge must not redraw the card");
        });
    }

    [Test]
    public async Task Participant_SetsABadgeForACardWithMessagesWaitingAndClearsItForOneWithNone()
    {
        _mailbox.SetPending(Card, Message("one"), Message("two"), Message("lapsed", expires: Now.AddMinutes(-1)));
        RecordingSurface surface = new();
        DeliveryViewParticipant participant = new(_ledger, _actions, WpfHost.Run(() => Section()));

        (await participant.GatherAsync(Snapshot(), CancellationToken.None))(surface);

        Assert.Multiple(() =>
        {
            Assert.That(surface.Set, Is.EqualTo(new[] { (Card, CardFacet.Badge("delivery.undelivered", 50, new UndeliveredBadge(2))) }),
                "a message past its expiry can no longer be handed over, so it is not counted");
            Assert.That(surface.Cleared, Is.EqualTo(new[] { (OtherCard, "delivery.undelivered") }));
            Assert.That(participant.MinimumInterval, Is.GreaterThan(TimeSpan.Zero));
        });
    }

    [Test]
    public async Task Ledger_ListsEveryStateNewestFirst()
    {
        SessionMessage queued = Message("queued", minutes: 6);
        SessionMessage lapsed = Message("lapsed", minutes: 5, expires: Now.AddMinutes(-1));
        SessionMessage handed = Message("handed", minutes: 4);
        SessionMessage seen = Message("seen", minutes: 3);
        SessionMessage expired = Message("expired", minutes: 2);
        SessionMessage closed = Message("closed", minutes: 1);
        _mailbox.SetPending(Card, queued, lapsed);
        _mailbox.SetDelivered(Card,
            new DeliveryReceipt(handed, SessionId, HookEvents.PostToolUse, Now.AddMinutes(10), null),
            new DeliveryReceipt(seen, SessionId, HookEvents.UserPromptSubmit, Now.AddMinutes(10), Now.AddMinutes(11)));
        _mailbox.ExpiredRecords.Add(new SetAsideMessage(expired, "expired before delivery", Now.AddMinutes(20)));
        _mailbox.ClosedRecords.Add(new SetAsideMessage(closed, "stopped", Now.AddMinutes(20)));

        IReadOnlyList<DeliveryRow> rows = await _ledger.ReadAsync(Card, Now, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(rows.Select(row => (row.FirstLine, row.State)), Is.EqualTo(new[]
            {
                ("queued", MessageState.Queued),
                ("lapsed", MessageState.Expired),
                ("handed", MessageState.Handed),
                ("seen", MessageState.Seen),
                ("expired", MessageState.Expired),
                ("closed", MessageState.Closed),
            }));
            Assert.That(rows[2].Detail, Does.Contain(HookEvents.PostToolUse));
            Assert.That(rows[3].Detail, Does.Contain(HookEvents.UserPromptSubmit).And.Contain("seen in the transcript"));
            Assert.That(rows[5].Detail, Does.Contain("stopped"));
        });
    }

    [Test]
    public async Task Ledger_ShowsOnlyTheFirstLineAndCapsTheList()
    {
        _mailbox.SetPending(Card, [.. Enumerable.Range(0, DeliveryLedger.Limit + 5).Select(index => Message($"line {index}\nsecond line", minutes: index))]);

        IReadOnlyList<DeliveryRow> rows = await _ledger.ReadAsync(Card, Now, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(DeliveryLedger.Limit));
            Assert.That(rows[0].FirstLine, Is.EqualTo($"line {DeliveryLedger.Limit + 4}"));
        });
    }

    [Test]
    public void DeliverNow_IsOfferedOnlyForAnIdleSession()
    {
        Assert.Multiple(() =>
        {
            Assert.That(DeliverNowDecision.For(null).CanDeliver, Is.False);
            Assert.That(DeliverNowDecision.For(null).Reason, Does.Contain("No live session"));
            Assert.That(DeliverNowDecision.For(Live("waiting")).CanDeliver, Is.False);
            Assert.That(DeliverNowDecision.For(Live("waiting")).Reason, Does.Contain("waiting on the owner"));
            Assert.That(DeliverNowDecision.For(Live("busy")).CanDeliver, Is.False);
            Assert.That(DeliverNowDecision.For(Live("idle")).CanDeliver, Is.True);
        });
    }

    [Test]
    public async Task DeliverNow_WakesAnIdleSessionWhateverTheUrgencyAndSharesTheOnceOnlyRecord()
    {
        SessionMessage normal = Message("normal");
        SessionMessage urgent = Message("urgent") with { Urgency = MessageUrgency.Interrupt };
        _mailbox.SetPending(Card, normal, urgent);
        _actions.Observe(Snapshot(Live("idle")));

        string outcome = await _actions.DeliverNowAsync(Card, CancellationToken.None);

        IdleWakeParticipant idleWake = new(_mailbox, () => TimeSpan.FromHours(1), _ => NudgeOutcome.Sent, TimeSpan.Zero, _attempts);

        Assert.Multiple(() =>
        {
            Assert.That(_nudged.Select(session => session.SessionId), Is.EqualTo(new[] { SessionId }));
            Assert.That(outcome, Does.Contain("Woke"));
            Assert.That(_attempts.Contains(normal.Id) && _attempts.Contains(urgent.Id), Is.True);
            Assert.That(idleWake.Due(Snapshot(Live("idle", idleFor: TimeSpan.FromMinutes(5)))), Is.Empty,
                "the automatic wake must not type again for a message the owner already pushed");
        });
    }

    [TestCase("waiting")]
    [TestCase("busy")]
    public async Task DeliverNow_NeverTypesIntoASessionThatIsNotIdle(string status)
    {
        _mailbox.SetPending(Card, Message("normal"));
        _actions.Observe(Snapshot(Live(status)));

        string outcome = await _actions.DeliverNowAsync(Card, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_nudged, Is.Empty);
            Assert.That(outcome, Is.EqualTo(DeliverNowDecision.For(Live(status)).Reason));
        });
    }

    [Test]
    public async Task DeliverNow_DoesNothingForACardWithNoLiveSession()
    {
        _mailbox.SetPending(Card, Message("normal"));
        _actions.Observe(Snapshot());

        await _actions.DeliverNowAsync(Card, CancellationToken.None);

        Assert.That(_nudged, Is.Empty);
    }

    [Test]
    public async Task Withdraw_TakesTheMessageOutOfTheMailboxAndListsItAsWithdrawn()
    {
        SessionMessage message = Message("take me back");
        _mailbox.SetPending(Card, message);
        DeliveryRow row = (await _ledger.ReadAsync(Card, Now, CancellationToken.None)).Single();

        bool withdrawn = await _actions.WithdrawAsync(Card, row, CancellationToken.None);
        DeliveryRow after = (await _ledger.ReadAsync(Card, Now, CancellationToken.None)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(withdrawn, Is.True);
            Assert.That(_mailbox.WithdrawnRecords.Select(record => (record.Message.Id, record.AtUtc)), Is.EqualTo(new[] { (message.Id, Now.AddMinutes(30)) }));
            Assert.That((after.Id, after.State, after.FirstLine), Is.EqualTo((message.Id, MessageState.Withdrawn, "take me back")));
            Assert.That(after.Detail, Is.EqualTo($"Withdrawn at {DeliveryRow.Time(Now.AddMinutes(30))}"));
        });
    }

    [Test]
    public async Task Withdraw_RecordsNothingForAMessageASessionAlreadyTook()
    {
        SessionMessage message = Message("already taken");
        _mailbox.SetPending(Card, message);
        DeliveryRow row = (await _ledger.ReadAsync(Card, Now, CancellationToken.None)).Single();
        _mailbox.SetPending(Card, []);

        bool withdrawn = await _actions.WithdrawAsync(Card, row, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(withdrawn, Is.False);
            Assert.That(_mailbox.WithdrawnRecords, Is.Empty);
        });
    }

    [Test]
    public void Section_OffersDeliverNowAndWithdrawOnlyWhereTheyApply()
    {
        WpfHost.Run(() =>
        {
            DeliverySectionViewModel section = Section();
            DeliveryRow queued = DeliveryRow.Pending(Message("queued"), Now);
            DeliveryRow handed = DeliveryRow.Delivered(new DeliveryReceipt(Message("handed"), SessionId, HookEvents.Stop, Now, null));

            Assert.That(section.DeliverNowCommand.CanExecute(null), Is.False, "nothing is on show");

            section.Select(Card);
            section.Apply(Card, [queued, handed], DeliverNowDecision.For(Live("idle")));

            Assert.Multiple(() =>
            {
                Assert.That(section.DeliverNowCommand.CanExecute(null), Is.True);
                Assert.That(section.WithdrawCommand.CanExecute(section.Rows[0]), Is.True);
                Assert.That(section.WithdrawCommand.CanExecute(section.Rows[1]), Is.False, "a handed message cannot be taken back");
                Assert.That(section.Rows.Select(row => row.State), Is.EqualTo(new[] { "Queued", "Handed" }));
            });

            section.Apply(Card, [queued, handed], DeliverNowDecision.For(Live("waiting")));

            Assert.Multiple(() =>
            {
                Assert.That(section.DeliverNowCommand.CanExecute(null), Is.False);
                Assert.That(section.DeliverNowReason, Does.Contain("waiting on the owner"));
            });
        });
    }

    [Test]
    public void Section_IgnoresAReadForACardNoLongerOnShow()
    {
        WpfHost.Run(() =>
        {
            DeliverySectionViewModel section = Section();
            section.Select(Card);

            section.Apply(OtherCard, [DeliveryRow.Pending(Message("elsewhere"), Now)], null);

            Assert.That(section.Rows, Is.Empty);
        });
    }

    private DeliverySectionViewModel Section() => new(_actions, _ledger, new NoRefresh(), () => Now);

    private static SessionMessage Message(string text, int minutes = 0, DateTimeOffset? expires = null) =>
        new(SessionMessage.NewId(), Card, null, "sample.note", text, Now.AddMinutes(minutes), expires, MessageUrgency.Normal, null);

    private static LiveSession Live(string status, TimeSpan? idleFor = null) =>
        new(4242, SessionId, @"C:\work\repo", "sample", status, "cli", Now, Now, Now - (idleFor ?? TimeSpan.Zero));

    private static BoardSnapshot Snapshot(params LiveSession[] live) =>
        new([Workstream(Card, SessionId), Workstream(OtherCard, null)], live, Now);

    private static Workstream Workstream(string key, string? sessionId) =>
        new(key, key, "#208DD7", false, @"C:\work\repo", [], "Carry on.", 0, "Doing", false, false, false,
            sessionId, [], null, Now);

    private sealed class NoRefresh : IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }

    private sealed class RecordingSurface : IBoardSurface
    {
        public List<(string, CardFacet)> Set { get; } = [];

        public List<(string, string)> Cleared { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Set.Add((cardKey, facet));

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text)
        {
        }
    }

    private sealed class FakeMailbox : ISessionMailbox
    {
        private readonly Dictionary<string, List<SessionMessage>> _pending = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<DeliveryReceipt>> _delivered = new(StringComparer.OrdinalIgnoreCase);

        public List<SetAsideMessage> ExpiredRecords { get; } = [];

        public List<SetAsideMessage> ClosedRecords { get; } = [];

        public List<SetAsideMessage> WithdrawnRecords { get; } = [];

        public void SetPending(string cardKey, params SessionMessage[] messages) => _pending[cardKey] = [.. messages];

        public void SetDelivered(string cardKey, params DeliveryReceipt[] receipts) => _delivered[cardKey] = [.. receipts];

        public Task EnqueueAsync(SessionMessage message, CancellationToken cancellationToken) => throw new NotSupportedException();

        public IReadOnlyList<string> Cards() => [.. _pending.Keys];

        public IReadOnlyList<SessionMessage> Pending(string cardKey) =>
            _pending.TryGetValue(cardKey, out List<SessionMessage>? messages) ? [.. messages] : [];

        public IReadOnlyList<SessionMessage> Claim(string cardKey, string sessionId, string hookEvent, DateTimeOffset now) =>
            throw new NotSupportedException();

        public SessionMessage? ClaimOne(string messageId, string sessionId, string hookEvent, DateTimeOffset now) =>
            throw new NotSupportedException();

        public IReadOnlyList<DeliveryReceipt> Delivered(string cardKey) =>
            _delivered.TryGetValue(cardKey, out List<DeliveryReceipt>? receipts) ? [.. receipts] : [];

        public bool Withdraw(string messageId, DateTimeOffset now)
        {
            foreach (List<SessionMessage> messages in _pending.Values)
            {
                if (messages.FirstOrDefault(message => message.Id == messageId) is { } message)
                {
                    messages.Remove(message);
                    WithdrawnRecords.Add(new SetAsideMessage(message, "withdrawn", now));

                    return true;
                }
            }

            return false;
        }

        public IReadOnlyList<SetAsideMessage> Expired(string cardKey) => ExpiredRecords;

        public IReadOnlyList<SetAsideMessage> Closed(string cardKey) => ClosedRecords;

        public IReadOnlyList<SetAsideMessage> Withdrawn(string cardKey) => WithdrawnRecords;

        public void Confirm(string messageId, DateTimeOffset seenUtc) => throw new NotSupportedException();

        public bool Close(string messageId, string reason, DateTimeOffset now) => throw new NotSupportedException();

        public int Sweep(DateTimeOffset now) => throw new NotSupportedException();
    }
}
