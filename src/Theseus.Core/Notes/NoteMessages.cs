using Theseus.Core.Mailbox;

namespace Theseus.Core.Notes;

/// <summary>The fixed shapes of a note: its message kind, the frames a session reads, and its card log entries.</summary>
public static class NoteMessages
{
    public const string Kind = "notes.note";

    public const string SentLogKind = "note.sent";

    public const string ReceivedLogKind = "note.received";

    /// <summary>The folder under the receiving card's data folder that holds notes too long for a message.</summary>
    public const string FolderName = "notes";

    public const int MaxLength = 20_000;

    private const int MaxTitleInFrame = 200;

    public static readonly MessageKindInfo Info = new(Kind, MessageUrgency.Normal, DeliverMidTurn: true);

    /// <summary>How long a note waits for a session of its card before it is set aside as expired.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>Who a note is from, as the receiving session reads it: a card, or the owner when <paramref name="from"/> is null.</summary>
    public static string Header(NoteCard? from) => from is null
        ? "Note from the owner"
        : $"Note from card \"{Clipped(from.Title)}\" ({from.Key})";

    public static string Framed(NoteCard? from, string text) => $"{Header(from)}: {text}";

    /// <summary>The message for a note whose frame would not fit: the whole of it is in the file the pointer names.</summary>
    public static string InFile(NoteCard? from, string framed) =>
        $"{Header(from)}: {framed.Length} characters, in the file named below.";

    /// <summary>Why a note cannot be sent, or null when it can.</summary>
    public static string? Refusal(NoteCard? from, NoteCard to, string? text)
    {
        ArgumentNullException.ThrowIfNull(to);

        if (string.IsNullOrWhiteSpace(text))
        {
            return "A note needs some text.";
        }

        if (text.Length > MaxLength)
        {
            return $"A note is limited to {MaxLength} characters and this one has {text.Length}.";
        }

        if (from is not null && string.Equals(from.Key, to.Key, StringComparison.OrdinalIgnoreCase))
        {
            return $"A card cannot send a note to itself ({to.Key}).";
        }

        return null;
    }

    private static string Clipped(string title) =>
        title.Length <= MaxTitleInFrame ? title : title[..MaxTitleInFrame] + "...";
}
