using Theseus.Core.Mailbox;

namespace Theseus.Core.Review;

/// <summary>Where the owner's side of a thread stands with the card's session.</summary>
public enum BoardDelivery
{
    /// <summary>The owner wrote a comment that has not been sent.</summary>
    NotSent,

    /// <summary>Sent, and queued for a session of the card to take a turn.</summary>
    Waiting,

    /// <summary>Handed to a session by the hook; not yet read back from its transcript.</summary>
    Handed,

    /// <summary>Its token was read back from the session's transcript.</summary>
    Seen,

    /// <summary>The session wrote on the thread after the owner's last comment.</summary>
    Replied,

    /// <summary>Sent, and its time passed before any session took it.</summary>
    Expired,
}

public sealed record BoardCommentView(int Id, BoardAuthor Author, DateTimeOffset AtUtc, string Text, bool Sent, bool Mirrored, bool Unread);

/// <summary>One board thread as shown. Equal when everything shown is equal, so an unchanged thread is not redrawn.</summary>
/// <param name="Position">Whether the picked lines still stand; null when it was not asked for.</param>
/// <param name="HostThread">The host's own thread this one was matched to after mirroring, in words, when one was.</param>
public sealed record BoardThreadView(
    string Card,
    string Id,
    string Repository,
    string File,
    string? OldFile,
    DiffSet Set,
    BoardSide Side,
    int StartLine,
    int EndLine,
    string? Commit,
    BoardThreadStatus Status,
    BoardDelivery Delivery,
    BoardPosition? Position,
    IReadOnlyList<BoardSnapshotLine> Snapshot,
    IReadOnlyList<BoardCommentView> Comments,
    BoardMirror? Mirror,
    string? HostThread = null)
{
    public int Unread => Comments.Count(comment => comment.Unread);

    public int NotSent => Comments.Count(comment => comment is { Author: BoardAuthor.Owner, Sent: false });

    public bool Equals(BoardThreadView? other) =>
        other is not null
        && Card == other.Card
        && Id == other.Id
        && Repository == other.Repository
        && File == other.File
        && OldFile == other.OldFile
        && Set == other.Set
        && Side == other.Side
        && StartLine == other.StartLine
        && EndLine == other.EndLine
        && Commit == other.Commit
        && Status == other.Status
        && Delivery == other.Delivery
        && Position == other.Position
        && Mirror == other.Mirror
        && HostThread == other.HostThread
        && Snapshot.SequenceEqual(other.Snapshot)
        && Comments.SequenceEqual(other.Comments);

    public override int GetHashCode() => HashCode.Combine(Card, Id, Status, Delivery, Comments.Count);

    public static string Word(BoardDelivery delivery) => delivery switch
    {
        BoardDelivery.NotSent => "not sent",
        BoardDelivery.Waiting => "sent, waiting for a session turn",
        BoardDelivery.Handed => "handed to the session",
        BoardDelivery.Seen => "seen by the session",
        BoardDelivery.Replied => "replied",
        _ => "sent, but it expired before a session took it",
    };
}

/// <param name="NotSent">Owner's comments on open threads that have not been sent.</param>
/// <param name="Unread">Session's comments the owner has not had on show.</param>
public sealed record BoardCardView(string Card, IReadOnlyList<BoardThreadView> Threads, int NotSent, int Unread)
{
    public static BoardCardView None(string card) => new(card, [], 0, 0);

    public bool Equals(BoardCardView? other) =>
        other is not null && Card == other.Card && NotSent == other.NotSent && Unread == other.Unread && Threads.SequenceEqual(other.Threads);

    public override int GetHashCode() => HashCode.Combine(Card, NotSent, Unread, Threads.Count);
}

/// <summary>Where the messages sent to one card stand in its mailbox, by message id.</summary>
public sealed record BoardQueue(IReadOnlySet<string> Waiting, IReadOnlySet<string> Handed, IReadOnlySet<string> Seen, IReadOnlySet<string> Expired)
{
    public static BoardQueue None { get; } = new(new HashSet<string>(), new HashSet<string>(), new HashSet<string>(), new HashSet<string>());

    public static BoardQueue Of(ISessionMailbox mailbox, string cardKey, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(mailbox);

        ILookup<bool, string> pending = mailbox.Pending(cardKey)
            .ToLookup(message => message.ExpiresUtc is { } expires && expires <= now, message => message.Id);
        ILookup<bool, string> delivered = mailbox.Delivered(cardKey).ToLookup(receipt => receipt.SeenUtc is not null, receipt => receipt.Message.Id);

        return new BoardQueue(
            new HashSet<string>(pending[false], StringComparer.Ordinal),
            new HashSet<string>(delivered[false], StringComparer.Ordinal),
            new HashSet<string>(delivered[true], StringComparer.Ordinal),
            new HashSet<string>(pending[true].Concat(mailbox.Expired(cardKey).Select(record => record.Message.Id)), StringComparer.Ordinal));
    }
}

/// <summary>How an attempt to mirror a thread to the pull request host ended. Mirrored only when the pack's action said ok.</summary>
/// <param name="Outcome">One word per way a pack action can end, or <c>not-run</c> when the action was not started.</param>
public sealed record BoardMirrorResult(bool Mirrored, string Outcome, string Words, string? Url = null);

/// <summary>Whether a thread can be mirrored now, and to which pull request.</summary>
/// <param name="Why">Why it cannot, when it cannot.</param>
public sealed record BoardMirrorTarget(string? PullRequestUrl, string? Repo, int PullRequestId, string? Why)
{
    public bool CanMirror => Why is null;

    public static BoardMirrorTarget No(string why) => new(null, null, 0, why);
}
