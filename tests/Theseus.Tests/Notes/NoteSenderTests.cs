using Theseus.Core.Cards;
using Theseus.Core.Mailbox;
using Theseus.Core.Notes;
using static Theseus.Tests.Notes.NoteFixtures;

namespace Theseus.Tests.Notes;

[TestFixture]
public class NoteSenderTests
{
    private string _root = string.Empty;
    private FileSessionMailbox _mailbox = null!;
    private CardLog _log = null!;
    private NoteSender _sender = null!;

    private static NoteCard From => Card("card-a", "Card A", CardSessionState.Working);

    private static NoteCard To => Card("card-b", "Card B", CardSessionState.Idle);

    private string CardsRoot => Path.Combine(_root, "cards");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-notes-{Guid.NewGuid():N}");
        MessageKinds kinds = new();
        kinds.Register(NoteMessages.Info);
        _mailbox = new FileSessionMailbox(Path.Combine(_root, "mailbox"), kinds);
        _log = new CardLog(CardsRoot);
        _sender = new NoteSender(_mailbox, kinds, _log, CardsRoot, () => Now);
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
    public async Task SendAsync_QueuesTheNoteForTheTargetCardInItsFixedFrame()
    {
        SentNote sent = await _sender.SendAsync(From, To, "The schema changed.", CancellationToken.None);

        SessionMessage message = _mailbox.Pending("card-b").Single();

        Assert.Multiple(() =>
        {
            Assert.That(message.Id, Is.EqualTo(sent.MessageId));
            Assert.That(message.Text, Is.EqualTo("Note from card \"Card A\" (card-a): The schema changed."));
            Assert.That(message.Kind, Is.EqualTo("notes.note"));
            Assert.That(message.SessionId, Is.Null, "whichever session of the card takes a turn next");
            Assert.That(message.Urgency, Is.EqualTo(MessageUrgency.Normal));
            Assert.That(message.Pointer, Is.Null);
            Assert.That(message.ExpiresUtc, Is.EqualTo(Now + NoteMessages.Lifetime));
            Assert.That(_mailbox.Pending("card-a"), Is.Empty);
        });
    }

    [Test]
    public async Task SendAsync_FramesANoteFromTheOwner()
    {
        await _sender.SendAsync(null, To, "Stop after this step.", CancellationToken.None);

        Assert.That(_mailbox.Pending("card-b").Single().Text, Is.EqualTo("Note from the owner: Stop after this step."));
    }

    [Test]
    public async Task SendAsync_WritesANoteThatWouldNotFitToAFileUnderTheTargetCardAndPointsAtIt()
    {
        string text = new('n', SessionMessage.MaxTextLength);

        SentNote sent = await _sender.SendAsync(From, To, text, CancellationToken.None);

        SessionMessage message = _mailbox.Pending("card-b").Single();
        string framed = $"Note from card \"Card A\" (card-a): {text}";

        Assert.Multiple(() =>
        {
            Assert.That(sent.Pointer, Is.EqualTo(message.Pointer));
            Assert.That(message.Pointer, Does.StartWith(Path.Combine(CardsRoot, "card-b", "notes")));
            Assert.That(File.ReadAllText(message.Pointer!), Is.EqualTo(framed), "the whole note, never cut short");
            Assert.That(message.Text, Is.EqualTo($"Note from card \"Card A\" (card-a): {framed.Length} characters, in the file named below."));
            Assert.That(message.Render(), Does.EndWith($"\nDetail: {message.Pointer}"));
        });
    }

    [Test]
    public async Task SendAsync_LogsTheNoteOnBothCards()
    {
        SentNote sent = await _sender.SendAsync(From, To, "The schema changed.", CancellationToken.None);

        CardLogEntry onSender = await _log.ReadAsync("card-a", CancellationToken.None).SingleAsync();
        CardLogEntry onTarget = await _log.ReadAsync("card-b", CancellationToken.None).SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(onSender, Is.EqualTo(new CardLogEntry(Now, "note.sent", "The schema changed.", "card-b", sent.MessageId)));
            Assert.That(onTarget, Is.EqualTo(new CardLogEntry(Now, "note.received", "The schema changed.", "card-a", sent.MessageId)));
        });
    }

    [Test]
    public async Task SendAsync_LogsANoteFromTheOwnerOnlyOnTheTargetWithNoRelatedCard()
    {
        SentNote sent = await _sender.SendAsync(null, To, "Stop after this step.", CancellationToken.None);

        CardLogEntry onTarget = await _log.ReadAsync("card-b", CancellationToken.None).SingleAsync();

        Assert.That(onTarget, Is.EqualTo(new CardLogEntry(Now, "note.received", "Stop after this step.", null, sent.MessageId)));
    }

    [Test]
    public void SendAsync_RefusesANoteToTheSendingCardAndQueuesNothing()
    {
        Assert.ThrowsAsync<ArgumentException>(() => _sender.SendAsync(From, From, "hello", CancellationToken.None));
        Assert.That(_mailbox.Cards(), Is.Empty);
    }
}
