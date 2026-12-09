using Theseus.Core.Mailbox;

namespace Theseus.Tests.Mailbox;

[TestFixture]
public class FileSessionMailboxTests
{
    private const string Card = "contact-forms";
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private const string OtherSessionId = "99999999-2222-3333-4444-555555555555";
    private const string Note = "sample.note";
    private const string MidTurn = "sample.event";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private MessageKinds _kinds = null!;
    private FileSessionMailbox _mailbox = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-mailbox-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _kinds = new MessageKinds();
        _kinds.Register(new MessageKindInfo(Note, MessageUrgency.Normal, DeliverMidTurn: false));
        _kinds.Register(new MessageKindInfo(MidTurn, MessageUrgency.Normal, DeliverMidTurn: true));
        _mailbox = new FileSessionMailbox(_root, _kinds);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public async Task EnqueueAsync_KeepsMessagesInTheOrderTheyWereCreated()
    {
        await Enqueue(Message("third", Now.AddSeconds(2)));
        await Enqueue(Message("first", Now));
        await Enqueue(Message("second", Now.AddSeconds(1)));

        Assert.That(_mailbox.Pending(Card).Select(message => message.Text), Is.EqualTo(new[] { "first", "second", "third" }));
    }

    [Test]
    public async Task EnqueueAsync_WritesUnderTheCardsPendingFolderWithASortableName()
    {
        SessionMessage message = Message("first", Now);

        await Enqueue(message);

        Assert.That(File.Exists(Path.Combine(_root, Card, "pending", $"20261201T0900000000000-{message.Id}.json")), Is.True);
    }

    [Test]
    public void EnqueueAsync_RefusesAKindNobodyRegistered()
    {
        SessionMessage message = Message("hello", Now) with { Kind = "never.registered" };

        Assert.That(async () => await Enqueue(message),
            Throws.InvalidOperationException.With.Message.Contains("never.registered"));
    }

    [Test]
    public void EnqueueAsync_RefusesTextOverTheLimitAndNamesTheLimit()
    {
        SessionMessage message = Message(new string('x', SessionMessage.MaxTextLength + 1), Now);

        Assert.That(async () => await Enqueue(message),
            Throws.ArgumentException.With.Message.Contains("1024").And.Message.Contains("pointer"));
    }

    [Test]
    public async Task EnqueueAsync_AcceptsTextExactlyAtTheLimit()
    {
        await Enqueue(Message(new string('x', SessionMessage.MaxTextLength), Now));

        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
    }

    [TestCase(@"..\elsewhere")]
    [TestCase("a/b")]
    [TestCase("")]
    [TestCase("trailing.")]
    public void EnqueueAsync_RefusesACardKeyThatCouldLeaveTheMailbox(string cardKey)
    {
        SessionMessage message = Message("hello", Now) with { CardKey = cardKey };

        Assert.That(async () => await Enqueue(message), Throws.ArgumentException);
    }

    [Test]
    public void EnqueueAsync_RefusesASessionIdThatIsNotOne()
    {
        SessionMessage message = Message("hello", Now) with { SessionId = "not-a-session" };

        Assert.That(async () => await Enqueue(message), Throws.ArgumentException);
    }

    [Test]
    public async Task EnqueueAsync_RoundTripsEveryField()
    {
        SessionMessage message = new(SessionMessage.NewId(), Card, SessionId, Note, "Read the detail.", Now,
            Now.AddHours(1), MessageUrgency.Interrupt, @"C:\data\detail.md")
        {
            Attributes = new Dictionary<string, string> { ["from"] = "another-card" },
        };

        await Enqueue(message);

        SessionMessage read = _mailbox.Pending(Card).Single();

        Assert.Multiple(() =>
        {
            Assert.That(read with { Attributes = message.Attributes }, Is.EqualTo(message));
            Assert.That(read.Attributes["from"], Is.EqualTo("another-card"));
        });
    }

    [Test]
    public void Render_StartsWithTheBoardTokenSoItSurvivesTruncation()
    {
        SessionMessage message = Message("The build finished.", Now);

        Assert.That(message.Render(), Does.StartWith($"[board:{message.Id}] The build finished."));
    }

    [Test]
    public void Render_NamesThePointerAfterTheText()
    {
        SessionMessage message = Message("The build finished.", Now) with { Pointer = @"C:\data\detail.md" };

        Assert.That(message.Render(), Does.EndWith(@"Detail: C:\data\detail.md"));
    }

    [Test]
    public async Task Claim_MovesTheMessageToDeliveredWithAReceipt()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);

        IReadOnlyList<SessionMessage> claimed = _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now.AddMinutes(1));

        DeliveryReceipt receipt = _mailbox.Delivered(Card).Single();

        Assert.Multiple(() =>
        {
            Assert.That(claimed.Single().Id, Is.EqualTo(message.Id));
            Assert.That(_mailbox.Pending(Card), Is.Empty);
            Assert.That(receipt.Message.Id, Is.EqualTo(message.Id));
            Assert.That(receipt.SessionId, Is.EqualTo(SessionId));
            Assert.That(receipt.HookEvent, Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That(receipt.DeliveredUtc, Is.EqualTo(Now.AddMinutes(1)));
            Assert.That(receipt.SeenUtc, Is.Null);
        });
    }

    [Test]
    public async Task Claim_HandsAMessageToExactlyOneCaller()
    {
        await Enqueue(Message("hello", Now));

        Assert.That(_mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now), Has.Count.EqualTo(1));
        Assert.That(_mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now), Is.Empty);
    }

    [Test]
    public async Task Claim_NeverDeliversTheSameMessageTwiceWhenHooksClaimAtOnce()
    {
        const int messages = 40;
        const int claimers = 8;

        for (int index = 0; index < messages; index++)
        {
            await Enqueue(Message($"message {index}", Now.AddMilliseconds(index)));
        }

        using Barrier barrier = new(claimers);
        List<SessionMessage>[] taken = new List<SessionMessage>[claimers];

        Thread[] threads = [.. Enumerable.Range(0, claimers).Select(claimer => new Thread(() =>
        {
            FileSessionMailbox own = new(_root, new MessageKinds());
            List<SessionMessage> mine = [];

            barrier.SignalAndWait();

            while (own.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now) is { Count: > 0 } claimed)
            {
                mine.AddRange(claimed);
            }

            taken[claimer] = mine;
        }))];

        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        List<string> ids = [.. taken.SelectMany(mine => mine).Select(message => message.Id)];

        Assert.Multiple(() =>
        {
            Assert.That(ids, Is.Unique, "two hooks were both given the same message");
            Assert.That(ids, Has.Count.EqualTo(messages));
            Assert.That(_mailbox.Delivered(Card), Has.Count.EqualTo(messages));
            Assert.That(_mailbox.Pending(Card), Is.Empty);
        });
    }

    [Test]
    public async Task Claim_AtTheEndOfATurnTakesOnlyKindsThatMayBlockIt()
    {
        await Enqueue(Message("a note", Now));
        await Enqueue(StopMessage(Now.AddSeconds(1)));

        IReadOnlyList<SessionMessage> claimed = _mailbox.Claim(Card, SessionId, HookEvents.Stop, Now.AddSeconds(2));

        Assert.Multiple(() =>
        {
            Assert.That(claimed.Select(message => message.Kind), Is.EqualTo(new[] { MessageKinds.Stop }));
            Assert.That(_mailbox.Pending(Card).Single().Text, Is.EqualTo("a note"));
        });
    }

    [Test]
    public async Task Claim_BetweenToolCallsTakesOnlyKindsAllowedMidTurn()
    {
        await Enqueue(Message("a note", Now));
        await Enqueue(Message("an event", Now.AddSeconds(1)) with { Kind = MidTurn });
        await Enqueue(StopMessage(Now.AddSeconds(2)));

        IReadOnlyList<SessionMessage> claimed = _mailbox.Claim(Card, SessionId, HookEvents.PostToolUse, Now.AddSeconds(3));

        Assert.That(claimed.Select(message => message.Text), Is.EqualTo(new[] { "an event" }));
    }

    [Test]
    public async Task Claim_OnSessionStartLeavesAStopWhereItIs()
    {
        await Enqueue(Message("a note", Now));
        await Enqueue(StopMessage(Now.AddSeconds(1)));

        IReadOnlyList<SessionMessage> claimed = _mailbox.Claim(Card, SessionId, HookEvents.SessionStart, Now.AddSeconds(2));

        Assert.That(claimed.Select(message => message.Text), Is.EqualTo(new[] { "a note" }),
            "a session that starts after a stop was asked is not the session that was asked");
    }

    [Test]
    public async Task Claim_TakesNothingOnAnEventTheBoardDoesNotDeliverOn()
    {
        await Enqueue(Message("a note", Now));

        Assert.That(_mailbox.Claim(Card, SessionId, "PreCompact", Now), Is.Empty);
    }

    [Test]
    public async Task Claim_LeavesAMessageAddressedToAnotherSession()
    {
        await Enqueue(Message("for another", Now) with { SessionId = OtherSessionId });
        await Enqueue(Message("for anyone", Now.AddSeconds(1)));

        IReadOnlyList<SessionMessage> claimed = _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now.AddSeconds(2));

        Assert.That(claimed.Select(message => message.Text), Is.EqualTo(new[] { "for anyone" }));
    }

    [Test]
    public async Task Claim_LeavesAnExpiredMessageForTheSweep()
    {
        await Enqueue(Message("stale", Now) with { ExpiresUtc = Now.AddMinutes(5) });

        Assert.That(_mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now.AddMinutes(5)), Is.Empty);
        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Claim_DeliversOldestFirstWithinTheBudgetAndLeavesTheRestPending()
    {
        for (int index = 0; index < 5; index++)
        {
            await Enqueue(Message($"{index}{new string('x', 1023)}", Now.AddSeconds(index)));
        }

        IReadOnlyList<SessionMessage> first = _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now.AddMinutes(1));
        IReadOnlyList<SessionMessage> second = _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(first.Select(message => message.Text[0]), Is.EqualTo(new[] { '0', '1' }));
            Assert.That(DeliveryPolicy.Render(first), Has.Length.LessThanOrEqualTo(DeliveryPolicy.TotalBudget));
            Assert.That(second.Select(message => message.Text[0]), Is.EqualTo(new[] { '2', '3' }));
            Assert.That(_mailbox.Pending(Card).Single().Text[0], Is.EqualTo('4'));
        });
    }

    [Test]
    public async Task Claim_AlwaysFitsOneMessageOfTheLargestSize()
    {
        await Enqueue(Message(new string('x', SessionMessage.MaxTextLength), Now) with
        {
            Pointer = new string('p', SessionMessage.MaxPointerLength),
        });

        Assert.That(_mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now), Has.Count.EqualTo(1));
    }

    [TestCase(@"..\elsewhere", SessionId)]
    [TestCase(Card, "not-a-session")]
    public async Task Claim_TakesNothingForAnIdentifierThatIsNotOne(string cardKey, string sessionId)
    {
        await Enqueue(Message("hello", Now));

        Assert.That(_mailbox.Claim(cardKey, sessionId, HookEvents.UserPromptSubmit, Now), Is.Empty);
    }

    [Test]
    public async Task ClaimOne_TakesTheNamedMessageOnce()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);

        Assert.That(_mailbox.ClaimOne(message.Id, SessionId, HookEvents.Stop, Now)?.Id, Is.EqualTo(message.Id));
        Assert.That(_mailbox.ClaimOne(message.Id, SessionId, HookEvents.Stop, Now), Is.Null);
    }

    [Test]
    public async Task Withdraw_TakesBackAMessageNobodyHasClaimed()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);

        Assert.That(_mailbox.Withdraw(message.Id, Now.AddMinutes(1)), Is.True);
        Assert.That(_mailbox.Pending(Card), Is.Empty);
    }

    [Test]
    public async Task Withdraw_KeepsTheMessageOnDiskAsWithdrawnWithWhen()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);

        _mailbox.Withdraw(message.Id, Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(Described(_mailbox.Withdrawn(Card).Single()),
                Is.EqualTo((message.Id, FileSessionMailbox.WithdrawnBeforeDelivery, Now.AddMinutes(1))));
            Assert.That(_mailbox.Withdrawn(Card).Single().Message.Text, Is.EqualTo("hello"));
            Assert.That(_mailbox.ClaimOne(message.Id, SessionId, HookEvents.Stop, Now.AddMinutes(2)), Is.Null);
            Assert.That(_mailbox.Expired(Card), Is.Empty);
        });
    }

    [Test]
    public async Task Sweep_PrunesAWithdrawnRecordOlderThanTheRetention()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);
        _mailbox.Withdraw(message.Id, Now);
        string record = Directory.GetFiles(Path.Combine(_root, Card, "withdrawn")).Single();

        File.SetLastWriteTimeUtc(record, Now.UtcDateTime);
        _mailbox.Sweep(Now + FileSessionMailbox.Retention - TimeSpan.FromMinutes(1));
        int keptWithin = _mailbox.Withdrawn(Card).Count;
        _mailbox.Sweep(Now + FileSessionMailbox.Retention + TimeSpan.FromMinutes(1));

        Assert.That((keptWithin, _mailbox.Withdrawn(Card).Count), Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task Confirm_ReplacesARecordWhileAReaderHoldsItOpen()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);
        _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now);
        string record = Directory.GetFiles(Path.Combine(_root, Card, "delivered")).Single();

        using (FileStream reader = new(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            _mailbox.Confirm(message.Id, Now.AddSeconds(30));
        }

        Assert.That(_mailbox.Delivered(Card).Single().SeenUtc, Is.EqualTo(Now.AddSeconds(30)));
    }

    [Test]
    public async Task Withdraw_CannotTakeBackAMessageAlreadyDelivered()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);
        _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now);

        Assert.That(_mailbox.Withdraw(message.Id, Now), Is.False);
        Assert.That(_mailbox.Delivered(Card), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Confirm_RecordsWhenTheTokenWasSeenAndKeepsTheFirstTime()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);
        _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now);

        _mailbox.Confirm(message.Id, Now.AddSeconds(30));
        _mailbox.Confirm(message.Id, Now.AddSeconds(90));

        Assert.That(_mailbox.Delivered(Card).Single().SeenUtc, Is.EqualTo(Now.AddSeconds(30)));
    }

    [Test]
    public async Task Close_TakesADeliveredMessageOutOfDeliveredAndKeepsTheReason()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);
        _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now);

        Assert.That(_mailbox.Close(message.Id, "finished with", Now.AddMinutes(2)), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(_mailbox.Delivered(Card), Is.Empty);
            Assert.That(Described(_mailbox.Closed(Card).Single()), Is.EqualTo((message.Id, "finished with", Now.AddMinutes(2))));
        });
    }

    [Test]
    public async Task Close_LeavesAMessageThatIsStillPending()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);

        Assert.That(_mailbox.Close(message.Id, "finished with", Now), Is.False);
        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Sweep_SetsAnExpiredMessageAsideWithTheReasonRatherThanDeletingIt()
    {
        SessionMessage stale = Message("stale", Now) with { ExpiresUtc = Now.AddMinutes(5) };
        await Enqueue(stale);
        await Enqueue(Message("fresh", Now.AddSeconds(1)) with { ExpiresUtc = Now.AddHours(5) });
        await Enqueue(Message("never expires", Now.AddSeconds(2)));

        int expired = _mailbox.Sweep(Now.AddMinutes(10));

        Assert.Multiple(() =>
        {
            Assert.That(expired, Is.EqualTo(1));
            Assert.That(_mailbox.Pending(Card).Select(message => message.Text), Is.EqualTo(new[] { "fresh", "never expires" }));
            Assert.That(Described(_mailbox.Expired(Card).Single()),
                Is.EqualTo((stale.Id, FileSessionMailbox.ExpiredBeforeDelivery, Now.AddMinutes(10))));
        });
    }

    [Test]
    public async Task Sweep_PrunesRecordsOlderThanTheRetentionPeriod()
    {
        SessionMessage message = Message("hello", Now);
        await Enqueue(message);
        _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now);

        DateTimeOffset written = File.GetLastWriteTimeUtc(Directory.GetFiles(Path.Combine(_root, Card, "delivered")).Single());

        Assert.That(_mailbox.Sweep(written + FileSessionMailbox.Retention - TimeSpan.FromMinutes(1)), Is.Zero);
        Assert.That(_mailbox.Delivered(Card), Has.Count.EqualTo(1));

        _mailbox.Sweep(written + FileSessionMailbox.Retention + TimeSpan.FromMinutes(1));

        Assert.That(_mailbox.Delivered(Card), Is.Empty);
    }

    [Test]
    public void Sweep_CopesWithAMailboxNothingWasEverSentTo()
    {
        Assert.That(_mailbox.Sweep(Now), Is.Zero);
    }

    [Test]
    public async Task Cards_ListsEveryCardThatWasSentAMessage()
    {
        await Enqueue(Message("hello", Now));
        await Enqueue(Message("hello", Now) with { CardKey = "another-card" });

        Assert.That(_mailbox.Cards(), Is.EqualTo(new[] { "another-card", Card }));
    }

    private static (string Id, string Reason, DateTimeOffset AtUtc) Described(SetAsideMessage aside) =>
        (aside.Message.Id, aside.Reason, aside.AtUtc);

    private Task Enqueue(SessionMessage message) => _mailbox.EnqueueAsync(message, CancellationToken.None);

    private static SessionMessage Message(string text, DateTimeOffset created) =>
        new(SessionMessage.NewId(), Card, null, Note, text, created, null, MessageUrgency.Normal, null);

    private static SessionMessage StopMessage(DateTimeOffset created) =>
        new(SessionMessage.NewId(), Card, SessionId, MessageKinds.Stop, "Write a handoff and stop.", created,
            created.AddHours(4), MessageUrgency.Interrupt, null);
}
