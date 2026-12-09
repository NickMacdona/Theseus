using System.Text;
using Theseus.Core.Cards;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Notes;

/// <param name="MessageId">The mailbox message carrying the note.</param>
/// <param name="Pointer">The file holding the whole note, when it was too long for the message.</param>
public sealed record SentNote(string MessageId, string? Pointer);

/// <summary>
/// Sends a note to a card: one message in its mailbox, and an entry in the log of each card it
/// concerns. A note too long for a message is written whole to a file under the receiving card's
/// folder and the message points at it.
/// </summary>
public sealed class NoteSender(
    ISessionMailbox mailbox,
    MessageKinds kinds,
    ICardLog log,
    string cardsRoot,
    Func<DateTimeOffset> now)
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly CardPaths _paths = new(cardsRoot);

    /// <param name="from">The sending card, or null for a note from the owner.</param>
    /// <exception cref="ArgumentException">The note is refused; the message says why.</exception>
    public async Task<SentNote> SendAsync(NoteCard? from, NoteCard to, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(to);

        if (NoteMessages.Refusal(from, to, text) is { } refusal)
        {
            throw new ArgumentException(refusal, nameof(text));
        }

        DateTimeOffset sent = now();
        string framed = NoteMessages.Framed(from, text);
        SessionMessage message = kinds.Create(to.Key, null, NoteMessages.Kind, framed, sent, NoteMessages.Lifetime);
        string? pointer = null;

        if (framed.Length > SessionMessage.MaxTextLength)
        {
            pointer = Path.Combine(_paths.FolderFor(to.Key), NoteMessages.FolderName, $"{message.Id}.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(pointer)!);
            await File.WriteAllTextAsync(pointer, framed, Encoding, cancellationToken).ConfigureAwait(false);
            message = message with { Text = NoteMessages.InFile(from, framed), Pointer = pointer };
        }

        await mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);

        if (from is not null)
        {
            await log.AppendAsync(from.Key,
                new CardLogEntry(sent, NoteMessages.SentLogKind, text, to.Key, message.Id), cancellationToken).ConfigureAwait(false);
        }

        await log.AppendAsync(to.Key,
            new CardLogEntry(sent, NoteMessages.ReceivedLogKind, text, from?.Key, message.Id), cancellationToken).ConfigureAwait(false);

        return new SentNote(message.Id, pointer);
    }
}
