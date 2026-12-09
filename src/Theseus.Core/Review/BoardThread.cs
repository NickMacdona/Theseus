namespace Theseus.Core.Review;

public enum BoardThreadStatus
{
    Open,
    Resolved,
}

public enum BoardAuthor
{
    Owner,
    Session,
}

/// <summary>Which side of the diff a thread's lines are numbered on.</summary>
public enum BoardSide
{
    /// <summary>The file as the change leaves it.</summary>
    New,

    /// <summary>The file as it was: the thread is on lines the change removes.</summary>
    Old,
}

/// <param name="SessionId">The session that wrote it, for a session's comment.</param>
/// <param name="SentMessageId">The mailbox message that last carried an owner's comment to the card's session; null until it is sent.</param>
/// <param name="Mirrored">Whether it was posted to the pull request host.</param>
/// <param name="Read">For a session's comment, whether the owner has had it on show.</param>
public sealed record BoardComment(
    int Id,
    BoardAuthor Author,
    DateTimeOffset AtUtc,
    string Text,
    string? SessionId = null,
    string? SentMessageId = null,
    DateTimeOffset? SentUtc = null,
    bool Mirrored = false,
    bool Read = false);

/// <summary>One line of the diff as it stood when the thread was made.</summary>
/// <param name="Picked">Whether the line is one the thread is on, rather than one kept around it.</param>
public sealed record BoardSnapshotLine(DiffLineKind Kind, int? OldLine, int? NewLine, string Text, bool Picked);

/// <param name="ThreadUrl">The address the pack's action returned for the thread on the host, when it returned one.</param>
public sealed record BoardMirror(string PullRequestUrl, int PullRequestId, string? ThreadUrl, DateTimeOffset AtUtc);

/// <summary>
/// A review thread made on the board. Its lines are numbered on <see cref="Side"/> as the diff
/// showed them at <see cref="Commit"/>, or, for a change no commit held yet, in the worktree file
/// whose content hashed to <see cref="ContentHash"/>.
/// </summary>
/// <param name="Id">"B" and a number, unique within the card.</param>
/// <param name="Branch">The card's branch when the thread was made.</param>
/// <param name="Commit">The head commit the diff was read at; null when the change was not committed.</param>
/// <param name="Snapshot">The picked lines and a few around them, so the thread reads on its own after the code moves.</param>
public sealed record BoardThread(
    string Id,
    string Repository,
    string Worktree,
    string? Branch,
    string File,
    string? OldFile,
    DiffSet Set,
    BoardSide Side,
    int StartLine,
    int EndLine,
    string? Commit,
    string? ContentHash,
    IReadOnlyList<BoardSnapshotLine> Snapshot,
    BoardThreadStatus Status,
    DateTimeOffset CreatedUtc,
    IReadOnlyList<BoardComment> Comments,
    BoardMirror? Mirror = null)
{
    public IEnumerable<string> PickedText => Snapshot.Where(line => line.Picked).Select(line => line.Text);

    public IEnumerable<BoardComment> Unsent => Comments.Where(comment => comment is { Author: BoardAuthor.Owner, SentMessageId: null });
}

/// <summary>What is stored for one card, in its <see cref="BoardThreadStore.Section"/> section.</summary>
public sealed record BoardThreadFile(int NextNumber, IReadOnlyList<BoardThread> Threads)
{
    public static BoardThreadFile Empty { get; } = new(1, []);

    public BoardThread? Find(string id) =>
        Threads.FirstOrDefault(thread => string.Equals(thread.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    public BoardThreadFile With(BoardThread changed) =>
        this with { Threads = [.. Threads.Select(thread => thread.Id == changed.Id ? changed : thread)] };
}

/// <summary>Something asked of a board thread that cannot be done; the message is for whoever asked.</summary>
public sealed class BoardReviewRefusal(string message) : Exception(message);
