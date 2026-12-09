using System.Text;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;

namespace Theseus.Core.Review;

/// <summary>
/// The single surface for review threads made on the board: making one on picked diff lines
/// (<see cref="CreateThreadAsync"/>), the owner's and the session's comments, resolving, sending
/// to the card's session (<see cref="OpenInSessionAsync"/>, <see cref="SendAllAsync"/>), whether
/// each thread's lines still stand (<see cref="ViewAsync"/>), and mirroring to the pull request
/// host (<see cref="MirrorAsync"/>). The board's buttons and the sessions' tools both come through
/// here. Writing a comment never sends it: sending is a call of its own. Safe from any thread.
/// </summary>
public sealed class BoardReviewService : IDisposable
{
    /// <summary>How many diff lines are kept either side of the picked lines.</summary>
    public const int SnapshotContext = 3;

    public const int MaxCommentLength = 8000;

    private const int MaxKeptFiles = 200;

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly BoardThreadStore _store;
    private readonly DiffReader _diffs;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ICardLog _log;
    private readonly ISystemClock _clock;
    private readonly CardPaths _paths;
    private readonly BoardMirroring? _mirroring;
    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly Lock _gate = new();
    private readonly Dictionary<(string Worktree, string Commit, string File), IReadOnlyList<string>?> _lines = [];

    /// <param name="mirroring">Null when the board has no watch list or feed to find a pull request with.</param>
    public BoardReviewService(
        BoardThreadStore store,
        DiffReader diffs,
        ISessionMailbox mailbox,
        MessageKinds kinds,
        ICardLog log,
        ISystemClock clock,
        string cardsRoot,
        BoardMirroring? mirroring)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(diffs);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(clock);

        _store = store;
        _diffs = diffs;
        _mailbox = mailbox;
        _kinds = kinds;
        _log = log;
        _clock = clock;
        _paths = new CardPaths(cardsRoot);
        _mirroring = mirroring;
    }

    /// <summary>Raised on the calling thread after a thread changed.</summary>
    public event Action? Changed;

    public DiffReader Diffs => _diffs;

    /// <summary>
    /// Makes a thread on lines picked from one hunk of a file's diff, with the owner's first comment. Not sent.
    /// The lines must be next to each other in the diff. A selection holding any line of the new
    /// side is a thread on the new side, on those lines; one of removed lines only is on the old side.
    /// </summary>
    /// <exception cref="BoardReviewRefusal">Nothing was picked, the lines are not adjacent, or the comment is empty.</exception>
    public async Task<BoardThread> CreateThreadAsync(
        string card, string worktree, string? branch, DiffFile file, IReadOnlyList<DiffLine> picked, string comment, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(card);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(picked);

        string text = CheckedText(comment);
        (BoardSide side, int start, int end, IReadOnlyList<BoardSnapshotLine> snapshot) = Snapshot(file, picked);
        DateTimeOffset now = _clock.UtcNow;

        BoardThread made = await _store.UpdateAsync(card, held =>
        {
            BoardThread thread = new(
                $"B{held.NextNumber}", file.Repository, worktree, branch, file.Entry.Path, file.Entry.OldPath, file.Set, side, start, end,
                file.Commit, file.ContentHash, snapshot, BoardThreadStatus.Open, now, [new BoardComment(1, BoardAuthor.Owner, now, text)]);

            return (new BoardThreadFile(held.NextNumber + 1, [.. held.Threads, thread]), thread);
        }, cancellationToken).ConfigureAwait(false);

        Changed?.Invoke();

        return made;
    }

    /// <summary>Appends a comment by the owner. Not sent.</summary>
    public Task<BoardThread> AddOwnerCommentAsync(string card, string threadId, string comment, CancellationToken cancellationToken) =>
        ChangeAsync(card, threadId, (thread, now) => Appended(thread, BoardAuthor.Owner, CheckedText(comment), null, now), cancellationToken);

    /// <summary>Appends the session's reply. The owner's comments are untouched.</summary>
    public Task<BoardThread> ReplyAsync(string card, string threadId, string text, string sessionId, CancellationToken cancellationToken) =>
        ChangeAsync(card, threadId, (thread, now) => Appended(thread, BoardAuthor.Session, CheckedText(text), sessionId, now), cancellationToken);

    /// <param name="text">Appended as a comment by <paramref name="by"/> when given.</param>
    /// <exception cref="BoardReviewRefusal">The thread is already resolved.</exception>
    public Task<BoardThread> ResolveAsync(string card, string threadId, BoardAuthor by, string? text, string? sessionId, CancellationToken cancellationToken) =>
        ChangeAsync(card, threadId, (thread, now) =>
        {
            if (thread.Status == BoardThreadStatus.Resolved)
            {
                throw new BoardReviewRefusal($"Board review thread {thread.Id} is already resolved.");
            }

            BoardThread commented = string.IsNullOrWhiteSpace(text) ? thread : Appended(thread, by, CheckedText(text), sessionId, now);

            return commented with { Status = BoardThreadStatus.Resolved };
        }, cancellationToken);

    public Task<BoardThread> ReopenAsync(string card, string threadId, CancellationToken cancellationToken) =>
        ChangeAsync(card, threadId, (thread, _) => thread with { Status = BoardThreadStatus.Open }, cancellationToken);

    /// <summary>Records that the owner has had these threads' session comments on show.</summary>
    public async Task MarkReadAsync(string card, IReadOnlyCollection<string> threadIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(threadIds);

        bool changed = await _store.UpdateAsync(card, held =>
        {
            BoardThreadFile after = held;

            foreach (BoardThread thread in held.Threads.Where(thread =>
                         threadIds.Contains(thread.Id, StringComparer.OrdinalIgnoreCase)
                         && thread.Comments.Any(comment => comment is { Author: BoardAuthor.Session, Read: false })))
            {
                after = after.With(thread with
                {
                    Comments = [.. thread.Comments.Select(comment => comment.Author == BoardAuthor.Session ? comment with { Read = true } : comment)],
                });
            }

            return (after, !ReferenceEquals(after, held));
        }, cancellationToken).ConfigureAwait(false);

        if (changed)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Sends one thread to the card's session as one message: the owner's comments not sent before,
    /// or, when every comment was already sent, the whole thread again.
    /// </summary>
    /// <exception cref="BoardReviewRefusal">The card has no such thread.</exception>
    public async Task<SessionMessage> OpenInSessionAsync(string card, string threadId, CancellationToken cancellationToken)
    {
        await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            BoardThread thread = Required(await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false), card, threadId);
            List<BoardComment> unsent = [.. thread.Unsent];
            string whole = BoardReviewText.Whole(thread);
            SessionMessage message;

            if (unsent.Count == 0)
            {
                message = await SendAsync(card, BoardReviewText.WholeInFile(thread), whole, thread.Id, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                string framed = BoardReviewText.Comments(thread, unsent);

                message = framed.Length <= SessionMessage.MaxTextLength
                    ? await SendAsync(card, framed, null, thread.Id, cancellationToken).ConfigureAwait(false)
                    : await SendAsync(card, BoardReviewText.CommentsInFile(thread, unsent.Count), whole, thread.Id, cancellationToken).ConfigureAwait(false);
            }

            await MarkSentAsync(card, [thread.Id], message, cancellationToken).ConfigureAwait(false);

            return message;
        }
        finally
        {
            _sending.Release();
        }
    }

    /// <summary>
    /// Sends every open thread holding a comment of the owner's not sent before, as one message
    /// with one file holding them all. One such thread goes as <see cref="OpenInSessionAsync"/> sends it.
    /// </summary>
    /// <returns>The message, or null when nothing waits to be sent.</returns>
    public async Task<SessionMessage?> SendAllAsync(string card, CancellationToken cancellationToken)
    {
        List<BoardThread> waiting;

        await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            waiting = [.. (await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false)).Threads
                .Where(thread => thread.Status == BoardThreadStatus.Open && thread.Unsent.Any())];

            if (waiting.Count > 1)
            {
                string detail = string.Join("\n\n", waiting.Select(BoardReviewText.Whole));
                SessionMessage message = await SendAsync(card, BoardReviewText.Several(waiting, SessionMessage.MaxTextLength), detail, "all", cancellationToken)
                    .ConfigureAwait(false);

                await MarkSentAsync(card, [.. waiting.Select(thread => thread.Id)], message, cancellationToken).ConfigureAwait(false);

                return message;
            }
        }
        finally
        {
            _sending.Release();
        }

        return waiting.Count == 0 ? null : await OpenInSessionAsync(card, waiting[0].Id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the thread can be mirrored now, and where to.</summary>
    public async Task<BoardMirrorTarget> MirrorTargetAsync(string card, string threadId, CancellationToken cancellationToken)
    {
        if (_mirroring is null)
        {
            return BoardMirrorTarget.No("Pull requests are not read on this board.");
        }

        BoardThread thread = Required(await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false), card, threadId);

        return await _mirroring.TargetAsync(card, thread, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For each of the card's threads, whether it can be mirrored now.</summary>
    public async Task<IReadOnlyDictionary<string, BoardMirrorTarget>> MirrorTargetsAsync(string card, CancellationToken cancellationToken)
    {
        Dictionary<string, BoardMirrorTarget> targets = new(StringComparer.OrdinalIgnoreCase);

        foreach (BoardThread thread in (await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false)).Threads)
        {
            targets[thread.Id] = _mirroring is null
                ? BoardMirrorTarget.No("Pull requests are not read on this board.")
                : await _mirroring.TargetAsync(card, thread, cancellationToken).ConfigureAwait(false);
        }

        return targets;
    }

    /// <summary>A card's threads as they are kept, for matching against what else is known of the card.</summary>
    public async Task<IReadOnlyList<BoardThread>> ThreadsAsync(string card, CancellationToken cancellationToken) =>
        (await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false)).Threads;

    /// <summary>
    /// Runs the pack's action to post the thread's comments not mirrored before. The thread is
    /// marked as mirrored only when the action said ok.
    /// </summary>
    public async Task<BoardMirrorResult> MirrorAsync(string card, string threadId, CancellationToken cancellationToken)
    {
        BoardMirrorTarget target = await MirrorTargetAsync(card, threadId, cancellationToken).ConfigureAwait(false);

        if (!target.CanMirror || _mirroring is null)
        {
            return new BoardMirrorResult(false, "not-run", $"Not mirrored: {target.Why}");
        }

        BoardThread thread = Required(await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false), card, threadId);
        List<BoardComment> comments = [.. thread.Comments.Where(comment => !comment.Mirrored)];

        if (comments.Count == 0)
        {
            return new BoardMirrorResult(false, "not-run", "Nothing to mirror: every comment on the thread was mirrored before.", thread.Mirror?.ThreadUrl);
        }

        // Remembered before the action runs: the host may report the comment back before the action has answered.
        DateTimeOffset now = _clock.UtcNow;
        await _mirroring.RememberAsync(card, comments.Select(comment => comment.Text), now, cancellationToken).ConfigureAwait(false);

        PackActionResult ended = await _mirroring.RunAsync(BoardMirroring.Payload(target, thread, comments), cancellationToken).ConfigureAwait(false);
        BoardMirrorResult result = BoardMirroring.Describe(ended, target);

        if (result.Mirrored)
        {
            HashSet<int> posted = [.. comments.Select(comment => comment.Id)];

            await ChangeAsync(card, threadId, (held, _) => held with
            {
                Comments = [.. held.Comments.Select(comment => posted.Contains(comment.Id) ? comment with { Mirrored = true } : comment)],
                Mirror = new BoardMirror(target.PullRequestUrl!, target.PullRequestId, result.Url ?? held.Mirror?.ThreadUrl, now),
            }, cancellationToken).ConfigureAwait(false);
        }

        await _log.AppendAsync(card, new CardLogEntry(now, ReviewService.LogKind, $"Board review thread {thread.Id}: {result.Words}", null,
            result.Url ?? target.PullRequestUrl), cancellationToken).ConfigureAwait(false);
        TheseusLog.Information("Mirroring board thread {Thread} of {Card} ended {Outcome}", thread.Id, card, result.Outcome);

        return result;
    }

    /// <summary>
    /// Whether a text is a comment the board mirrored to the host for this card, or one that was
    /// about to be: answered from what has been read, so call after the card's threads were viewed.
    /// A text counts when it equals a mirrored comment once both are normalised as
    /// <see cref="EchoFingerprints.Normalise"/> does, or shares its fingerprint.
    /// </summary>
    public bool WasMirrored(string card, string text)
    {
        if (_store.Held(card) is not { } held)
        {
            return false;
        }

        string normal = EchoFingerprints.Normalise(text);
        string? fingerprint = EchoFingerprints.Of(text);

        return held.Threads
            .Where(thread => thread.Mirror is not null)
            .SelectMany(thread => thread.Comments)
            .Any(comment => comment.Mirrored
                            && (EchoFingerprints.Normalise(comment.Text) == normal
                                || (fingerprint is not null && EchoFingerprints.Of(comment.Text) == fingerprint)));
    }

    /// <summary>A card's threads as shown: open first, then by number.</summary>
    /// <param name="queue">Where the messages sent to a card stand in its mailbox; asked only for a card that has threads.</param>
    /// <param name="withPositions">Whether to read the files to say if each thread's lines still stand. Costs a git call per worktree whose head moved.</param>
    public async Task<BoardCardView> ViewAsync(string card, Func<string, BoardQueue> queue, bool withPositions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(queue);

        BoardThreadFile held = await _store.ReadAsync(card, cancellationToken).ConfigureAwait(false);

        if (held.Threads.Count == 0)
        {
            return BoardCardView.None(card);
        }

        BoardQueue queued = queue(card);
        Dictionary<string, string?> heads = new(StringComparer.OrdinalIgnoreCase);
        List<BoardThreadView> threads = [];

        foreach (BoardThread thread in held.Threads
                     .OrderBy(thread => thread.Status == BoardThreadStatus.Open ? 0 : 1)
                     .ThenBy(thread => Number(thread.Id)))
        {
            BoardPosition? position = withPositions ? await PositionAsync(thread, heads, cancellationToken).ConfigureAwait(false) : null;

            threads.Add(new BoardThreadView(card, thread.Id, thread.Repository, thread.File, thread.OldFile, thread.Set, thread.Side,
                thread.StartLine, thread.EndLine, thread.Commit, thread.Status, Delivery(thread, queued), position, thread.Snapshot,
                [.. thread.Comments.Select(comment => new BoardCommentView(comment.Id, comment.Author, comment.AtUtc, comment.Text,
                    comment.SentMessageId is not null, comment.Mirrored, comment is { Author: BoardAuthor.Session, Read: false }))],
                thread.Mirror));
        }

        return new BoardCardView(card, threads,
            threads.Where(thread => thread.Status == BoardThreadStatus.Open).Sum(thread => thread.NotSent),
            threads.Sum(thread => thread.Unread));
    }

    /// <summary>The cards that have ever had a board thread.</summary>
    public Task<IReadOnlyList<string>> CardsAsync(CancellationToken cancellationToken) => _store.CardsAsync(cancellationToken);

    public void Dispose() => _sending.Dispose();

    private static BoardThread Required(BoardThreadFile held, string card, string threadId) =>
        held.Find(threadId) ?? throw new BoardReviewRefusal(held.Threads.Count == 0
            ? $"Workstream {card} has no board review threads."
            : $"Workstream {card} has no board review thread '{threadId}'. Its threads: {string.Join(", ", held.Threads.Select(thread => thread.Id))}.");

    private static int Number(string id) => int.TryParse(id.AsSpan(1), out int number) ? number : int.MaxValue;

    private static string CheckedText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new BoardReviewRefusal("The comment is empty.");
        }

        string trimmed = text.Trim();

        return trimmed.Length <= MaxCommentLength
            ? trimmed
            : throw new BoardReviewRefusal($"The comment is {trimmed.Length} characters; the most a comment can hold is {MaxCommentLength}.");
    }

    private static BoardThread Appended(BoardThread thread, BoardAuthor author, string text, string? sessionId, DateTimeOffset now) =>
        thread with
        {
            Comments =
            [
                .. thread.Comments,
                new BoardComment(thread.Comments.Count == 0 ? 1 : thread.Comments.Max(comment => comment.Id) + 1, author,
                    now, text, sessionId),
            ],
        };

    private static (BoardSide Side, int Start, int End, IReadOnlyList<BoardSnapshotLine> Snapshot) Snapshot(DiffFile file, IReadOnlyList<DiffLine> picked)
    {
        if (picked.Count == 0)
        {
            throw new BoardReviewRefusal("No lines were picked.");
        }

        foreach (DiffHunk hunk in file.Body.Hunks)
        {
            List<int> indexes = [.. picked.Select(line => IndexOf(hunk.Lines, line)).Order()];

            if (indexes[0] < 0)
            {
                continue;
            }

            if (indexes[^1] - indexes[0] != indexes.Count - 1 || indexes.Distinct().Count() != indexes.Count)
            {
                throw new BoardReviewRefusal("The picked lines are not next to each other.");
            }

            List<DiffLine> chosen = [.. indexes.Select(index => hunk.Lines[index])];
            BoardSide side = chosen.Any(line => line.NewLine is not null) ? BoardSide.New : BoardSide.Old;
            List<int> numbers = [.. chosen.Select(line => side == BoardSide.New ? line.NewLine : line.OldLine).OfType<int>()];
            int from = Math.Max(0, indexes[0] - SnapshotContext);
            int to = Math.Min(hunk.Lines.Count - 1, indexes[^1] + SnapshotContext);
            List<BoardSnapshotLine> snapshot = [];

            for (int index = from; index <= to; index++)
            {
                DiffLine line = hunk.Lines[index];
                bool isPicked = index >= indexes[0] && index <= indexes[^1] && (side == BoardSide.Old || line.NewLine is not null);

                snapshot.Add(new BoardSnapshotLine(line.Kind, line.OldLine, line.NewLine, line.Text, isPicked));
            }

            return (side, numbers.Min(), numbers.Max(), snapshot);
        }

        throw new BoardReviewRefusal("The picked lines are not all in one hunk of this file's diff.");
    }

    private static int IndexOf(IReadOnlyList<DiffLine> lines, DiffLine wanted)
    {
        for (int index = 0; index < lines.Count; index++)
        {
            if (ReferenceEquals(lines[index], wanted) || lines[index] == wanted)
            {
                return index;
            }
        }

        return -1;
    }

    private static BoardDelivery Delivery(BoardThread thread, BoardQueue queue)
    {
        if (thread.Unsent.Any())
        {
            return BoardDelivery.NotSent;
        }

        BoardComment? lastOwner = thread.Comments.LastOrDefault(comment => comment.Author == BoardAuthor.Owner);

        if (lastOwner is null || thread.Comments[^1].Author == BoardAuthor.Session)
        {
            return BoardDelivery.Replied;
        }

        string id = lastOwner.SentMessageId!;

        return queue.Waiting.Contains(id) ? BoardDelivery.Waiting
            : queue.Expired.Contains(id) ? BoardDelivery.Expired
            : queue.Seen.Contains(id) ? BoardDelivery.Seen
            : BoardDelivery.Handed;
    }

    private async Task<BoardThread> ChangeAsync(string card, string threadId, Func<BoardThread, DateTimeOffset, BoardThread> change, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;

        BoardThread changed = await _store.UpdateAsync(card, held =>
        {
            BoardThread before = Required(held, card, threadId);
            BoardThread after = change(before, now);

            return (held.With(after), after);
        }, cancellationToken).ConfigureAwait(false);

        Changed?.Invoke();

        return changed;
    }

    private async Task MarkSentAsync(string card, IReadOnlyCollection<string> threadIds, SessionMessage message, CancellationToken cancellationToken)
    {
        await _store.UpdateAsync(card, held =>
        {
            BoardThreadFile after = held;

            foreach (BoardThread thread in held.Threads.Where(thread => threadIds.Contains(thread.Id)))
            {
                after = after.With(thread with
                {
                    Comments = [.. thread.Comments.Select(comment => comment.Author == BoardAuthor.Owner
                        ? comment with { SentMessageId = message.Id, SentUtc = message.CreatedUtc }
                        : comment)],
                });
            }

            return (after, true);
        }, cancellationToken).ConfigureAwait(false);

        Changed?.Invoke();
    }

    /// <param name="detail">Written whole to a file under the card's folder, which the message points at.</param>
    private async Task<SessionMessage> SendAsync(string card, string text, string? detail, string name, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        SessionMessage message = _kinds.Create(card, null, ReviewService.ThreadKind, text, now, ReviewService.Lifetime);

        if (detail is not null)
        {
            string pointer = Path.Combine(_paths.FolderFor(card), ReviewService.PointerFolder, $"board-{name}-{message.Id}.txt");

            Directory.CreateDirectory(Path.GetDirectoryName(pointer)!);
            await File.WriteAllTextAsync(pointer, detail, Encoding, cancellationToken).ConfigureAwait(false);
            message = message with { Pointer = pointer };
        }

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);
        await _log.AppendAsync(card, new CardLogEntry(now, ReviewService.LogKind, text, null, null), cancellationToken).ConfigureAwait(false);

        TheseusLog.Information("Sent {Card} a board review message {Message}", card, message.Id);

        return message;
    }

    private async Task<BoardPosition> PositionAsync(BoardThread thread, Dictionary<string, string?> heads, CancellationToken cancellationToken)
    {
        if (thread.Side == BoardSide.Old)
        {
            return BoardThreadPosition.Judge(thread, null);
        }

        try
        {
            if (thread.Set == DiffSet.Uncommitted)
            {
                if (!Directory.Exists(thread.Worktree))
                {
                    return new BoardPosition(BoardPositionKind.Unknown, Detail: "the worktree is not there");
                }

                (IReadOnlyList<string> Lines, string Hash)? onDisk = await DiffReader.LinesOnDiskAsync(thread.Worktree, thread.File, cancellationToken).ConfigureAwait(false);

                return onDisk is { } now && now.Hash == thread.ContentHash
                    ? new BoardPosition(BoardPositionKind.Current)
                    : BoardThreadPosition.Judge(thread, onDisk?.Lines);
            }

            if (!heads.TryGetValue(thread.Worktree, out string? head))
            {
                head = await _diffs.HeadAsync(thread.Worktree, cancellationToken).ConfigureAwait(false);
                heads[thread.Worktree] = head;
            }

            if (head is null)
            {
                return new BoardPosition(BoardPositionKind.Unknown, Detail: "the worktree is not there or has no commit");
            }

            if (head == thread.Commit)
            {
                return new BoardPosition(BoardPositionKind.Current);
            }

            (string, string, string) key = (thread.Worktree.ToUpperInvariant(), head, thread.File);
            IReadOnlyList<string>? lines;
            bool known;

            lock (_gate)
            {
                known = _lines.TryGetValue(key, out lines);
            }

            if (!known)
            {
                lines = await _diffs.LinesAtAsync(thread.Worktree, head, thread.File, cancellationToken).ConfigureAwait(false);

                lock (_gate)
                {
                    if (_lines.Count >= MaxKeptFiles)
                    {
                        _lines.Clear();
                    }

                    _lines[key] = lines;
                }
            }

            return BoardThreadPosition.Judge(thread, lines);
        }
        catch (Exception exception) when (exception is Streams.GitCommandException or Streams.GitTimeoutException or Streams.GitNotFoundException or IOException)
        {
            return new BoardPosition(BoardPositionKind.Unknown, Detail: exception.Message);
        }
    }
}
