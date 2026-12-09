using Theseus.Core.Cards;
using Theseus.Core.Mailbox;
using Theseus.Core.Notes;
using static Theseus.Tests.Notes.NoteFixtures;

namespace Theseus.Tests.Notes;

[TestFixture]
public class NoteHistoryTests
{
    private string _root = string.Empty;
    private CardLog _log = null!;
    private FileSessionMailbox _mailbox = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-notehistory-{Guid.NewGuid():N}");
        MessageKinds kinds = new();
        kinds.Register(NoteMessages.Info);
        _mailbox = new FileSessionMailbox(Path.Combine(_root, "mailbox"), kinds);
        _log = new CardLog(Path.Combine(_root, "cards"));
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
    public async Task ReadAsync_ListsOnlyNotesNewestFirstUpToTheLimit()
    {
        await _log.AppendAsync("card-a", new CardLogEntry(Now, "note.sent", "one", "card-b", "aaaaaaaaaaa1"), CancellationToken.None);
        await _log.AppendAsync("card-a", new CardLogEntry(Now.AddMinutes(1), "other.kind", "not a note", null, "aaaaaaaaaaa2"), CancellationToken.None);
        await _log.AppendAsync("card-a", new CardLogEntry(Now.AddMinutes(2), "note.received", "two", null, "aaaaaaaaaaa3"), CancellationToken.None);
        await _log.AppendAsync("card-a", new CardLogEntry(Now.AddMinutes(3), "note.sent", "three", "card-c", "aaaaaaaaaaa4"), CancellationToken.None);

        IReadOnlyList<NoteEntry> notes = await new NoteHistory(_log, _mailbox).ReadAsync("card-a", null, 2, CancellationToken.None);

        Assert.That(notes.Select(note => (note.Text, note.Sent, note.CounterpartKey)),
            Is.EqualTo(new[] { ("three", true, (string?)"card-c"), ("two", false, (string?)null) }));
    }

    [Test]
    public async Task ReadAsync_ReadsTheStateOfAReceivedNoteFromTheCardsOwnMailbox()
    {
        MessageKinds kinds = new();
        kinds.Register(NoteMessages.Info);
        SessionMessage message = kinds.Create("card-a", null, NoteMessages.Kind, "Note from the owner: hi", Now);
        await _mailbox.EnqueueAsync(message, CancellationToken.None);
        await _log.AppendAsync("card-a", new CardLogEntry(Now, "note.received", "hi", null, message.Id), CancellationToken.None);
        _mailbox.ClaimOne(message.Id, "aaaaaaaa-1111-4222-8333-444455556666", HookEvents.SessionStart, Now.AddMinutes(1));

        NoteEntry note = (await new NoteHistory(_log, _mailbox).ReadAsync("card-a", null, 10, CancellationToken.None)).Single();

        Assert.That(note.Delivery, Is.EqualTo(new NoteDelivery(NoteDeliveryState.Handed, HookEvents.SessionStart, Now.AddMinutes(1))));
    }
}
