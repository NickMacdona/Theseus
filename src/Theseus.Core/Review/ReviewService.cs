using System.Text;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Review;

/// <summary>
/// The single surface for review threads: it keeps what the event sources report
/// (<see cref="AcceptAsync"/>), knows which cards watch which pull request
/// (<see cref="UpdateWatchersAsync"/>), hands each watching card's sessions the new comments and
/// resolutions that qualify (<see cref="DeliverAsync"/>), and sends a whole thread again on demand
/// (<see cref="SendThreadAsync"/>). Every call is serialised, so it is safe from any thread.
/// <para>
/// A comment is judged once per card and the judgement is kept, so nothing is delivered twice
/// across repeats and restarts. It is "before watching" when the board already held it when the
/// card was first seen watching its pull request, or when the host dates it more than
/// <see cref="ClockSkew"/> before then: a source re-sends a thread whenever it changes, so the
/// first sighting of an old thread arrives after watching began.
/// </para>
/// </summary>
public sealed class ReviewService : IDisposable
{
    public const string CommentKind = "review.comment";

    public const string ResolvedKind = "review.resolved";

    public const string ThreadKind = "review.thread";

    public const string LogKind = "review";

    public const string PointerFolder = "review";

    /// <summary>How far the host's clock and the board's may disagree.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(10);

    /// <summary>How long a review message waits for a session of the card to take a turn.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public static readonly IReadOnlyList<MessageKindInfo> Kinds =
    [
        new(CommentKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(ResolvedKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(ThreadKind, MessageUrgency.Normal, DeliverMidTurn: true),
    ];

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ReviewThreadStore _store;
    private readonly ReviewCardLedger _cards;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ICardLog _log;
    private readonly ISystemClock _clock;
    private readonly CardPaths _paths;
    private readonly ReviewDeliverFrom _deliverFrom;
    private readonly TimeSpan _closedRetention;
    private readonly Func<string, CancellationToken, Task<PullRequestRecord?>> _find;
    private readonly Func<string, string, bool>? _mirroredFromBoard;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly HashSet<string> _dirty = new(StringComparer.Ordinal);
    private Dictionary<string, IReadOnlyList<string>> _watchers = new(StringComparer.Ordinal);
    private IReadOnlyList<CardWatch> _watches = [];
    private IReadOnlyList<PullRequestRecord> _records = [];

    /// <param name="mirroredFromBoard">Whether a text is one the board posted for a card when it mirrored a board thread: card, text.</param>
    public ReviewService(
        ReviewThreadStore store,
        ReviewCardLedger cards,
        ISessionMailbox mailbox,
        MessageKinds kinds,
        ICardLog log,
        ISystemClock clock,
        string cardsRoot,
        ReviewDeliverFrom deliverFrom,
        TimeSpan closedRetention,
        Func<string, CancellationToken, Task<PullRequestRecord?>> findPullRequest,
        Func<string, string, bool>? mirroredFromBoard = null)
    {
        ArgumentNullException.ThrowIfNull(findPullRequest);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(clock);

        _store = store;
        _cards = cards;
        _mailbox = mailbox;
        _kinds = kinds;
        _log = log;
        _clock = clock;
        _paths = new CardPaths(cardsRoot);
        _deliverFrom = deliverFrom;
        _closedRetention = closedRetention;
        _find = findPullRequest;
        _mirroredFromBoard = mirroredFromBoard;
    }

    /// <summary>Raised on the calling thread after a thread line changed what is kept.</summary>
    public event Action? Changed;

    /// <summary>The handler for <see cref="IPullRequestFeed.SubscribeThreads"/>. Bounded work; writes one file only when the line changed something.</summary>
    public async Task AcceptAsync(PullRequestThread thread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thread);

        bool changed;

        // Asked before the turn is taken: a thread line is handed on outside the feed's own turn.
        PullRequestRecord? record = await _find(thread.PullRequest.Url, cancellationToken).ConfigureAwait(false);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

            if (record is not null)
            {
                await AdoptAsync(thread.PullRequest.Url, record.Key, cancellationToken).ConfigureAwait(false);
            }

            StoredReviewPullRequest? pullRequest = _store.Apply(thread, record?.Key, _clock.UtcNow);

            changed = pullRequest is not null;

            if (pullRequest is not null)
            {
                await _store.WriteAsync(pullRequest, cancellationToken).ConfigureAwait(false);
                _dirty.Add(pullRequest.Key);
                _watchers.TryAdd(pullRequest.Key, CardsWatching(pullRequest));
            }
        }
        finally
        {
            _turn.Release();
        }

        if (changed)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Takes the board's current watch list and the pull requests the ledger holds: records which
    /// cards watch each pull request and since when, and drops the threads of pull requests closed
    /// for longer than the retention period.
    /// </summary>
    /// <param name="boardCards">Every card on the board, so what is kept for each can be read once.</param>
    public async Task UpdateWatchersAsync(
        IReadOnlyList<CardWatch> watches,
        IReadOnlyList<PullRequestRecord> records,
        IReadOnlyCollection<string> boardCards,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(watches);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(boardCards);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            await _cards.LoadAsync(boardCards.Concat(watches.Select(watch => watch.Card)), cancellationToken).ConfigureAwait(false);

            DateTimeOffset now = _clock.UtcNow;

            _watches = watches;
            _records = records;

            foreach (CardWatch watch in watches)
            {
                _cards.Watching(watch.Card, WatchedKeys(watch, records), now);
            }

            foreach (StoredReviewPullRequest provisional in _store.PullRequests.Where(held => held.Identity is null).ToList())
            {
                if (RecordOf(provisional) is { } known)
                {
                    await AdoptAsync(provisional.Url, known.Key, cancellationToken).ConfigureAwait(false);
                }
            }

            Dictionary<string, IReadOnlyList<string>> watchers = new(StringComparer.Ordinal);

            foreach (StoredReviewPullRequest pullRequest in _store.PullRequests.ToList())
            {
                PullRequestRecord? record = RecordOf(pullRequest);
                IReadOnlyList<string> cards = CardsWatching(pullRequest);

                if (record is null or { State.Status: not PullRequestStatus.Active }
                    && pullRequest.LastChangedUtc < now - _closedRetention)
                {
                    await _store.RemoveAsync(pullRequest, cancellationToken).ConfigureAwait(false);
                    _dirty.Remove(pullRequest.Key);
                    TheseusLog.Information("Dropped the review threads of {PullRequest}: closed and unchanged since {Changed}",
                        pullRequest.Url, pullRequest.LastChangedUtc);

                    continue;
                }

                watchers[pullRequest.Key] = cards;

                if (!_watchers.TryGetValue(pullRequest.Key, out IReadOnlyList<string>? before)
                    || !before.SequenceEqual(cards, StringComparer.OrdinalIgnoreCase))
                {
                    _dirty.Add(pullRequest.Key);
                }
            }

            _watchers = watchers;

            await _cards.SaveAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Whether some comment or resolution waits to be judged for a watching card.</summary>
    public async Task<bool> NeedsJudgementAsync(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return _dirty.Any(key => _store.FindByKey(key) is { } pullRequest
                                     && Undecided(pullRequest));
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Judges every comment and resolution not yet judged for each card watching its pull request,
    /// and sends one message per card for each that qualifies. Returns how many were sent. Call
    /// once the card's transcripts have been read up to now, so its own replies are recognised.
    /// </summary>
    public async Task<int> DeliverAsync(CancellationToken cancellationToken)
    {
        int sent = 0;

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            foreach (string key in _dirty.Order(StringComparer.Ordinal).ToList())
            {
                if (_store.FindByKey(key) is not { } pullRequest)
                {
                    _dirty.Remove(key);

                    continue;
                }

                sent += await JudgeAsync(pullRequest, cancellationToken).ConfigureAwait(false);
                _dirty.Remove(key);
            }

            await _cards.SaveAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }

        return sent;
    }

    /// <summary>Sends a whole thread to a card's sessions as a fresh message, whatever was sent before.</summary>
    /// <returns>The message, or null when the board holds no such thread.</returns>
    public async Task<SessionMessage?> SendThreadAsync(string cardKey, string pullRequestUrl, int threadId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(pullRequestUrl);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

            if (_store.Find(pullRequestUrl) is not { } pullRequest
                || pullRequest.Threads.FirstOrDefault(thread => thread.ThreadId == threadId) is not { } thread)
            {
                return null;
            }

            string whole = ReviewText.Thread(pullRequest, thread);

            return whole.Length <= SessionMessage.MaxTextLength
                ? await SendAsync(cardKey, ThreadKind, whole, null, pullRequest, cancellationToken).ConfigureAwait(false)
                : await SendAsync(cardKey, ThreadKind, ReviewText.ThreadInFile(pullRequest, thread), whole, pullRequest, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>What each card sees: the threads of the pull requests it watches, open first.</summary>
    /// <param name="queue">Where the messages sent to a card stand in its mailbox.</param>
    public async Task<IReadOnlyList<ReviewCardView>> ViewsAsync(
        IReadOnlyCollection<string> cardKeys, Func<string, ReviewQueue> queue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cardKeys);
        ArgumentNullException.ThrowIfNull(queue);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

            List<ReviewCardView> views = [];

            foreach (string card in cardKeys)
            {
                List<StoredReviewPullRequest> watched =
                [
                    .. _store.PullRequests
                        .Where(pullRequest => _watchers.TryGetValue(pullRequest.Key, out IReadOnlyList<string>? cards)
                                              && cards.Contains(card, StringComparer.OrdinalIgnoreCase))
                        .OrderBy(pullRequest => pullRequest.Id)
                        .ThenBy(pullRequest => pullRequest.Key, StringComparer.Ordinal),
                ];

                ReviewQueue queued = watched.Count == 0 ? ReviewQueue.None : queue(card);
                List<ReviewPullRequestView> pullRequests = [.. watched.Select(pullRequest => View(card, pullRequest, queued))];
                int open = pullRequests.Sum(pullRequest => pullRequest.Threads.Count(thread => thread.Status == PullRequestThreadStatus.Open));
                bool ownerWaiting = pullRequests.Any(pullRequest => pullRequest.Threads.Any(thread =>
                    thread.Comments.Any(comment => comment.IsOwner && comment.Delivery == ReviewDelivery.Waiting)));

                views.Add(new ReviewCardView(card, pullRequests, open, ownerWaiting));
            }

            return views;
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();

    private static IEnumerable<string> WatchedKeys(CardWatch watch, IReadOnlyList<PullRequestRecord> records) =>
        watch.PullRequests
            .Concat(records.Where(watch.Watches).SelectMany(record => record.Urls))
            .Select(ReviewThreadStore.KeyFor)
            .Concat(records.Where(watch.Watches).Select(record => record.Key))
            .Distinct(StringComparer.Ordinal);

    private async Task AdoptAsync(string url, string identity, CancellationToken cancellationToken)
    {
        if (await _store.AdoptAsync(url, identity, cancellationToken).ConfigureAwait(false) is not { } adopted)
        {
            return;
        }

        _dirty.Remove(adopted.OldKey);
        _watchers.Remove(adopted.OldKey);
        _dirty.Add(adopted.PullRequest.Key);

        TheseusLog.Information("The review threads kept under the address {Url} are now kept as {Identity}", url, identity);
    }

    private PullRequestRecord? RecordOf(StoredReviewPullRequest pullRequest) =>
        _records.FirstOrDefault(known => known.Key == pullRequest.Identity)
        ?? _records.FirstOrDefault(known => known.IsAt(pullRequest.Url) || pullRequest.Urls.Any(known.IsAt));

    /// <summary>When the card began watching the pull request, under whichever of its names that was first recorded.</summary>
    private DateTimeOffset? WatchedSince(string card, StoredReviewPullRequest pullRequest)
    {
        List<DateTimeOffset> seen =
        [
            .. pullRequest.Urls
                .Append(pullRequest.Url)
                .Select(ReviewThreadStore.KeyFor)
                .Append(pullRequest.Key)
                .Distinct(StringComparer.Ordinal)
                .Select(key => _cards.WatchedSince(card, key))
                .OfType<DateTimeOffset>(),
        ];

        return seen.Count == 0 ? null : seen.Min();
    }

    private IReadOnlyList<string> CardsWatching(StoredReviewPullRequest pullRequest)
    {
        PullRequestRecord? record = RecordOf(pullRequest);

        return
        [
            .. _watches
                .Where(watch => record is not null ? watch.Watches(record) : watch.PullRequests.Any(pullRequest.IsAt))
                .Select(watch => watch.Card)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
    }

    private IReadOnlyList<string> WatchersOf(StoredReviewPullRequest pullRequest) =>
        _watchers.TryGetValue(pullRequest.Key, out IReadOnlyList<string>? cards) ? cards : [];

    private bool Undecided(StoredReviewPullRequest pullRequest)
    {
        IReadOnlyList<string> cards = WatchersOf(pullRequest);

        return pullRequest.Threads.Any(thread =>
            thread.Comments.Any(comment => cards.Any(card => !comment.Decisions.ContainsKey(card)))
            || (thread.ResolvedSeenUtc is not null && cards.Any(card => !thread.Resolution.ContainsKey(card))));
    }

    private async Task<int> JudgeAsync(StoredReviewPullRequest pullRequest, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> cards = WatchersOf(pullRequest);
        int sent = 0;
        bool changed = false;

        try
        {
            foreach (StoredReviewThread thread in pullRequest.Threads)
            {
                foreach (StoredReviewComment comment in ReviewText.Ordered(thread))
                {
                    foreach (string card in cards)
                    {
                        if (comment.Decisions.ContainsKey(card))
                        {
                            continue;
                        }

                        ReviewDecision decision = await JudgeAsync(card, pullRequest, thread, comment, cancellationToken).ConfigureAwait(false);

                        comment.Decisions[card] = decision;
                        changed = true;
                        sent += decision.Outcome == ReviewOutcome.Delivered ? 1 : 0;
                    }
                }

                if (thread.ResolvedSeenUtc is not { } resolvedAt)
                {
                    continue;
                }

                foreach (string card in cards)
                {
                    if (thread.Resolution.ContainsKey(card))
                    {
                        continue;
                    }

                    DateTimeOffset now = _clock.UtcNow;

                    if (WatchedSince(card, pullRequest) is { } since && since <= resolvedAt)
                    {
                        SessionMessage message = await SendAsync(card, ResolvedKind, ReviewText.Resolved(pullRequest, thread), null,
                            pullRequest, cancellationToken).ConfigureAwait(false);

                        thread.Resolution[card] = new ReviewDecision(ReviewOutcome.Delivered, now, message.Id);
                        sent++;
                    }
                    else
                    {
                        thread.Resolution[card] = new ReviewDecision(ReviewOutcome.BeforeWatching, now, null);
                    }

                    changed = true;
                }
            }
        }
        finally
        {
            // Written after the messages are queued: stopping between the two repeats a message on
            // the next start, where writing first would lose it without a trace.
            if (changed)
            {
                await _store.WriteAsync(pullRequest, CancellationToken.None).ConfigureAwait(false);
            }
        }

        return sent;
    }

    private async Task<ReviewDecision> JudgeAsync(
        string card,
        StoredReviewPullRequest pullRequest,
        StoredReviewThread thread,
        StoredReviewComment comment,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        DateTimeOffset since = WatchedSince(card, pullRequest) ?? now;

        if (comment.FirstSeenUtc < since || comment.AtUtc < since - ClockSkew)
        {
            return new ReviewDecision(ReviewOutcome.BeforeWatching, now, null);
        }

        if (_deliverFrom == ReviewDeliverFrom.Owner && !comment.IsOwner)
        {
            return new ReviewDecision(ReviewOutcome.NotFromOwner, now, null);
        }

        if (_mirroredFromBoard?.Invoke(card, comment.Text) == true)
        {
            return new ReviewDecision(ReviewOutcome.MirroredFromBoard, now, null);
        }

        if (_cards.SenderOf(comment.Text, card) is { } sender)
        {
            return string.Equals(sender, card, StringComparison.OrdinalIgnoreCase)
                ? new ReviewDecision(ReviewOutcome.SentBySession, now, null)
                : new ReviewDecision(ReviewOutcome.SentByAnotherSession, now, null, sender);
        }

        string framed = ReviewText.Comment(pullRequest, thread, comment);
        SessionMessage message = framed.Length <= SessionMessage.MaxTextLength
            ? await SendAsync(card, CommentKind, framed, null, pullRequest, cancellationToken).ConfigureAwait(false)
            : await SendAsync(card, CommentKind, ReviewText.CommentInFile(pullRequest, thread, comment),
                ReviewText.Thread(pullRequest, thread), pullRequest, cancellationToken).ConfigureAwait(false);

        return new ReviewDecision(ReviewOutcome.Delivered, now, message.Id);
    }

    /// <param name="detail">Written whole to a file under the card's folder, which the message points at.</param>
    private async Task<SessionMessage> SendAsync(
        string card, string kind, string text, string? detail, StoredReviewPullRequest pullRequest, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        SessionMessage message = _kinds.Create(card, null, kind, text, now, Lifetime);

        if (detail is not null)
        {
            string pointer = Path.Combine(_paths.FolderFor(card), PointerFolder, $"pr-{pullRequest.Id}-{message.Id}.txt");

            Directory.CreateDirectory(Path.GetDirectoryName(pointer)!);
            await File.WriteAllTextAsync(pointer, detail, Encoding, cancellationToken).ConfigureAwait(false);
            message = message with { Pointer = pointer };
        }

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);
        await _log.AppendAsync(card, new CardLogEntry(now, LogKind, text, null, pullRequest.Url), cancellationToken).ConfigureAwait(false);

        TheseusLog.Information("Sent {Card} a {Kind} message about {PullRequest}", card, kind, pullRequest.Url);

        return message;
    }

    private ReviewPullRequestView View(string card, StoredReviewPullRequest pullRequest, ReviewQueue queued) =>
        new(pullRequest.Url, pullRequest.Id, pullRequest.Title,
        [
            .. pullRequest.Threads
                .OrderBy(thread => thread.Status == PullRequestThreadStatus.Open ? 0 : 1)
                .ThenBy(thread => thread.ThreadId)
                .Select(thread => new ReviewThreadView(pullRequest.Url, pullRequest.Id, pullRequest.Title, thread.ThreadId,
                    thread.Status, thread.File, thread.Line, thread.Commit,
                    [.. ReviewText.Ordered(thread).Select(comment => Comment(card, comment, queued))])),
        ]);

    private static ReviewCommentView Comment(string card, StoredReviewComment comment, ReviewQueue queued)
    {
        comment.Decisions.TryGetValue(card, out ReviewDecision? decision);

        ReviewDelivery delivery = decision switch
        {
            null => ReviewDelivery.Waiting,
            { Outcome: ReviewOutcome.Delivered, MessageId: { } id } when queued.Waiting.Contains(id) => ReviewDelivery.Waiting,
            { Outcome: ReviewOutcome.Delivered, MessageId: { } id } when queued.Expired.Contains(id) => ReviewDelivery.Expired,
            { Outcome: ReviewOutcome.Delivered } => ReviewDelivery.Delivered,
            { Outcome: ReviewOutcome.SentBySession } => ReviewDelivery.SentBySession,
            { Outcome: ReviewOutcome.SentByAnotherSession } => ReviewDelivery.SentByAnotherSession,
            { Outcome: ReviewOutcome.BeforeWatching } => ReviewDelivery.BeforeWatching,
            { Outcome: ReviewOutcome.MirroredFromBoard } => ReviewDelivery.MirroredFromBoard,
            _ => ReviewDelivery.NotFromOwner,
        };

        return new ReviewCommentView(comment.Id, comment.Author, comment.IsOwner, comment.AtUtc, comment.Text, delivery, decision?.OtherCard);
    }
}
