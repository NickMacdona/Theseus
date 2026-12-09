using Theseus.Core.Abstractions;
using Theseus.Core.Mailbox;
using Theseus.Core.Stopping;

namespace Theseus.Tests.Mailbox;

/// <summary>What the adapter does beyond the stop store contract, which StopRequestStoreTests runs over it.</summary>
[TestFixture]
public class MailboxStopRequestsTests
{
    private const string Card = "contact-forms";
    private const string SessionId = "11111111-2222-3333-4444-555555555555";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _data = string.Empty;
    private TheseusPaths _paths = null!;
    private FileSessionMailbox _mailbox = null!;
    private MailboxStopRequests _stops = null!;

    [SetUp]
    public void SetUp()
    {
        _data = Path.Combine(Path.GetTempPath(), $"theseus-stops-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_data);
        _paths = new TheseusPaths(_data, Path.Combine(_data, "claude-home"));

        MessageKinds kinds = new();
        kinds.Register(new MessageKindInfo("sample.note", MessageUrgency.Normal, DeliverMidTurn: true, BlocksTurnEnd: true));
        _mailbox = new FileSessionMailbox(_paths.MailboxRoot, kinds);
        _stops = new MailboxStopRequests(_mailbox, _paths, new FixedClock(Now));
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_data, recursive: true);

    [Test]
    public void Write_EnqueuesAMessageOfKindStopForTheWorkstreamsCard()
    {
        _stops.Write(Request());

        SessionMessage message = _mailbox.Pending(Card).Single();

        Assert.Multiple(() =>
        {
            Assert.That(message.Kind, Is.EqualTo(MessageKinds.Stop));
            Assert.That(message.SessionId, Is.EqualTo(SessionId));
            Assert.That(message.ExpiresUtc, Is.EqualTo(Now.AddHours(4)));
        });
    }

    [Test]
    public void Write_IndexesTheSessionSoAHookWithNoCardInItsEnvironmentDeliversTheStop()
    {
        _stops.Write(Request());

        StopHookDelivery delivery = HookProgram.Run(
            [],
            () => $$"""{"session_id":"{{SessionId}}","hook_event_name":"Stop","stop_hook_active":false}""",
            name => name == TheseusPaths.DataVariable ? _data : null,
            Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(delivery.ExitCode, Is.EqualTo(2));
            Assert.That(delivery.StandardError, Does.EndWith("Write a handoff and stop."));
            Assert.That(_stops.Delivered(SessionId), Is.Not.Null);
            Assert.That(_stops.Waiting(SessionId), Is.Null);
        });
    }

    [Test]
    public void Write_KeepsTheLaunchRecordedInTheIndexWhenItMovesTheSessionToAnotherCard()
    {
        SessionIndex index = new(_paths.SessionIndexDirectory);
        index.Write(new SessionIndexEntry(SessionId, "another-card", "launch-1", true, Now.AddHours(-1)));

        _stops.Write(Request());

        Assert.That(index.Find(SessionId), Is.EqualTo(new SessionIndexEntry(SessionId, Card, "launch-1", true, Now)));
    }

    [Test]
    public void Write_PutsARequestLongerThanAMessageInAFileAndStillReturnsItsWords()
    {
        string longText = string.Join(' ', Enumerable.Repeat("Write the handoff.", 200));

        _stops.Write(Request() with { Text = longText });

        SessionMessage message = _mailbox.Pending(Card).Single();

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo(StopMessage.TextInPointerNotice));
            Assert.That(File.ReadAllText(message.Pointer!), Is.EqualTo(longText));
            Assert.That(_stops.Waiting(SessionId)!.Text, Is.EqualTo(longText));
        });
    }

    [Test]
    public void Claim_ReadsALongRequestsWordsWhileAnotherHandleHasItsFileOpenForWriting()
    {
        string words = new('w', SessionMessage.MaxTextLength + 200);
        _stops.Write(Request() with { Text = words });
        string detail = Directory.GetFiles(Path.Combine(_paths.MailboxRoot, Card, "detail")).Single();

        using FileStream other = new(detail, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        Assert.That(_stops.Claim(SessionId)?.Text, Is.EqualTo(words));
    }

    [Test]
    public void Cancel_KeepsTheStopOnDiskAsWithdrawn()
    {
        _stops.Write(Request());

        bool cancelled = _stops.Cancel(SessionId);

        Assert.That(cancelled, Is.True);
        Assert.That(_mailbox.Withdrawn(Card).Single().AtUtc, Is.EqualTo(Now));
    }

    [Test]
    public async Task Delivered_IgnoresADeliveredMessageThatIsNotAStop()
    {
        SessionMessage note = new(SessionMessage.NewId(), Card, SessionId, "sample.note", "A note.", Now, null,
            MessageUrgency.Normal, null);
        await _mailbox.EnqueueAsync(note, CancellationToken.None);
        _mailbox.Claim(Card, SessionId, HookEvents.Stop, Now);

        Assert.Multiple(() =>
        {
            Assert.That(_mailbox.Delivered(Card), Has.Count.EqualTo(1));
            Assert.That(_stops.Delivered(SessionId), Is.Null, "only a delivered stop may lead to /exit being typed");
            Assert.That(_stops.Handed(), Is.Empty);
            Assert.That(_stops.Retire(SessionId), Is.False);
        });
    }

    [Test]
    public async Task Cancel_LeavesOtherKindsOfMessageForTheSessionAlone()
    {
        await _mailbox.EnqueueAsync(new SessionMessage(SessionMessage.NewId(), Card, SessionId, "sample.note", "A note.",
            Now, null, MessageUrgency.Normal, null), CancellationToken.None);
        _stops.Write(Request());

        Assert.That(_stops.Cancel(SessionId), Is.True);
        Assert.That(_mailbox.Pending(Card).Single().Kind, Is.EqualTo("sample.note"));
    }

    [Test]
    public void Retire_KeepsTheStopOnDiskAsClosedRatherThanDeletingIt()
    {
        _stops.Write(Request());
        _stops.Claim(SessionId);

        _stops.Retire(SessionId);

        Assert.That(_mailbox.Closed(Card).Single().Reason, Is.EqualTo(MailboxStopRequests.Retired));
    }

    [Test]
    public void Sweep_RecordsAnUndeliveredStopAsExpired()
    {
        _stops.Write(Request());

        Assert.That(_stops.Sweep(Now.AddHours(5)), Is.EqualTo(1));
        Assert.That(_mailbox.Expired(Card).Single().Reason, Is.EqualTo(FileSessionMailbox.ExpiredBeforeDelivery));
    }

    private static PendingStopRequest Request() =>
        new(SessionId, Card, "Contact forms", "Write a handoff and stop.", Now, Now.AddHours(4));

    private sealed class FixedClock(DateTimeOffset now) : ISystemClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }
}
