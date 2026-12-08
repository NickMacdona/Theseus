using Theseus.Core.Mailbox;
using Theseus.Core.Stopping;

namespace Theseus.Tests.Stopping;

[TestFixture]
public class StopMessageTests
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";
    private const string OtherSessionId = "99999999-2222-3333-4444-555555555555";

    private static readonly DateTimeOffset Asked = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void From_MakesAMessageOfKindStopThatRoundTripsBackToTheRequest()
    {
        PendingStopRequest request = Request() with { HandoffPath = @"C:\work\handoff.md" };

        SessionMessage message = StopMessage.From(request, "abc123", detailPath: null);

        Assert.Multiple(() =>
        {
            Assert.That(message.Kind, Is.EqualTo(MessageKinds.Stop));
            Assert.That(message.Urgency, Is.EqualTo(MessageUrgency.Interrupt));
            Assert.That(message.CardKey, Is.EqualTo("contact-forms"));
            Assert.That(StopMessage.ToRequest(message, _ => null), Is.EqualTo(request));
        });
    }

    [Test]
    public void From_PutsARequestTooLongForAMessageBehindAPointer()
    {
        PendingStopRequest request = Request() with { Text = new string('x', 3000) };

        SessionMessage message = StopMessage.From(request, "abc123", @"C:\data\detail.txt");

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Has.Length.LessThanOrEqualTo(SessionMessage.MaxTextLength));
            Assert.That(message.Pointer, Is.EqualTo(@"C:\data\detail.txt"));
            Assert.That(StopMessage.ToRequest(message, path => path == @"C:\data\detail.txt" ? request.Text : null),
                Is.EqualTo(request));
        });
    }

    [Test]
    public void ToRequest_IsNullForAMessageThatIsNotAStop()
    {
        Assert.That(StopMessage.ToRequest(Note(SessionId), _ => null), Is.Null);
    }

    [Test]
    public void DeliveredStop_FindsTheStopThisSessionWasHanded()
    {
        DeliveryReceipt stop = Receipt(StopMessage.From(Request(), "stop1", null), Asked.AddMinutes(1));

        Assert.That(StopMessage.DeliveredStop([Receipt(Note(SessionId), Asked), stop], SessionId), Is.SameAs(stop));
    }

    [Test]
    public void DeliveredStop_IsNullWhenOnlyOtherKindsOfMessageWereDelivered()
    {
        IReadOnlyList<DeliveryReceipt> delivered = [Receipt(Note(SessionId), Asked), Receipt(Note(null), Asked)];

        Assert.That(StopMessage.DeliveredStop(delivered, SessionId), Is.Null,
            "a delivered note is not a stop, and typing /exit after one would close a session nobody asked to stop");
    }

    [Test]
    public void DeliveredStop_IsNullForAStopHandedToAnotherSession()
    {
        DeliveryReceipt stop = Receipt(StopMessage.From(Request() with { SessionId = OtherSessionId }, "stop1", null), Asked);

        Assert.That(StopMessage.DeliveredStop([stop], SessionId), Is.Null);
    }

    [Test]
    public void DeliveredStop_TakesTheLatestWhenASessionWasHandedMoreThanOne()
    {
        DeliveryReceipt earlier = Receipt(StopMessage.From(Request(), "stop1", null), Asked);
        DeliveryReceipt later = Receipt(StopMessage.From(Request(), "stop2", null), Asked.AddMinutes(30));

        Assert.That(StopMessage.DeliveredStop([later, earlier], SessionId), Is.SameAs(later));
    }

    [Test]
    public void DeliveredStop_IsNullWithoutASession()
    {
        Assert.That(StopMessage.DeliveredStop([Receipt(StopMessage.From(Request(), "stop1", null), Asked)], null), Is.Null);
    }

    [Test]
    public void DeliveredStop_OfADeliveredNoteNeverLeadsToClosing()
    {
        DeliveryReceipt? delivered = StopMessage.DeliveredStop([Receipt(Note(SessionId), Asked)], SessionId);
        PendingStopRequest? request = delivered is null ? null : StopMessage.ToRequest(delivered.Message, _ => null);

        Assert.That(SessionClosing.ShouldClose(request, Asked.AddMinutes(1), "idle", Asked, Asked.AddMinutes(5), alreadyAsked: false),
            Is.False);
    }

    private static PendingStopRequest Request() =>
        new(SessionId, "contact-forms", "Contact forms", "Write a handoff and stop.", Asked, Asked.AddHours(4));

    private static SessionMessage Note(string? sessionId) =>
        new("note1", "contact-forms", sessionId, "sample.note", "A note.", Asked, null, MessageUrgency.Normal, null);

    private static DeliveryReceipt Receipt(SessionMessage message, DateTimeOffset delivered) =>
        new(message, message.SessionId ?? SessionId, HookEvents.Stop, delivered, null);
}
