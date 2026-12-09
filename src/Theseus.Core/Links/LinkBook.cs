using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Links;

/// <param name="MadeBySession">The session of <paramref name="Card"/> asking, or null for the owner.</param>
public sealed record LinkRequest(string Card, string CardTitle, LinkBlocker Blocker, string? Reason, string? MadeBySession);

/// <summary>Who asks for a change to a link: the owner, or a session of a card.</summary>
public sealed record LinkActor(string? Card, string? Session)
{
    public static LinkActor Owner { get; } = new(null, null);

    public bool IsOwner => Card is null;
}

/// <param name="Link">The link made, changed or found; null when refused.</param>
/// <param name="AlreadyLinked">The card already had an open link to the same blocker, which is returned.</param>
public sealed record LinkOutcome(BlockLink? Link, bool AlreadyLinked, string? Refusal);

/// <summary>
/// Every blocked-by link, kept on each blocked card's <c>links</c> section and indexed in memory by
/// blocker. Clears a link when the ledger shows its blocker merged, tells the blocked card once, and
/// logs on the blocked card and the cards holding the blocker. A link to a pull request has the
/// blocked card watch it, so an event source reports its merge, for as long as the link is open.
/// Safe from any thread.
/// </summary>
/// <remarks>
/// <see cref="OnFactAsync"/> runs inside a feed handler, where the feed must not be called; every
/// other entry point reads the feed before it takes its turn on the book, never while holding it.
/// </remarks>
public sealed class LinkBook
{
    public const string Section = "links";

    public const int MaxReasonLength = 300;

    public const int MaxClosedKept = 50;

    public const string ClearedKind = "links.blocker-cleared";

    public const string AbandonedKind = "links.blocker-abandoned";

    public const string LogLinked = "link.linked";

    public const string LogCleared = "link.cleared";

    public const string LogWithdrawn = "link.withdrawn";

    public const string LogAbandoned = "link.blocker-abandoned";

    /// <summary>How long a message waits in the blocked card's mailbox for one of its sessions to take a turn.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public static readonly IReadOnlyList<MessageKindInfo> Kinds =
    [
        new(ClearedKind, MessageUrgency.Interrupt, DeliverMidTurn: true),
        new(AbandonedKind, MessageUrgency.Normal, DeliverMidTurn: true),
    ];

    private readonly ICardDataStore _data;
    private readonly ICardLog _log;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ISystemClock _clock;
    private readonly ICardWatchList _watches;
    private readonly IPullRequestFeed _feed;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly Dictionary<string, List<BlockLink>> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PullRequestRecord> _records = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<BlockLink>> _byPullRequest = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<BlockLink>> _byBlockerCard = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public LinkBook(
        ICardDataStore data,
        ICardLog log,
        ISessionMailbox mailbox,
        MessageKinds kinds,
        ISystemClock clock,
        ICardWatchList watches,
        IPullRequestFeed feed)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(watches);
        ArgumentNullException.ThrowIfNull(feed);

        _data = data;
        _log = log;
        _mailbox = mailbox;
        _kinds = kinds;
        _clock = clock;
        _watches = watches;
        _feed = feed;
    }

    public async Task<LinkOutcome> LinkAsync(LinkRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyList<PullRequestRecord> records = await _feed.RecordsAsync(cancellationToken).ConfigureAwait(false);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            Merge(records);

            string? reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

            if (reason is { Length: > MaxReasonLength })
            {
                return Refused($"The reason is {reason.Length} characters; at most {MaxReasonLength} are kept.");
            }

            if (request.Blocker.IsCard && Same(request.Blocker.Target, request.Card))
            {
                return Refused($"A card cannot block on itself: {LinkTexts.Card(request.CardTitle, request.Card)} was named as its own blocker.");
            }

            if (Links(request.Card).FirstOrDefault(link => link.IsOpen && link.Blocker.Same(request.Blocker)) is { } existing)
            {
                return new LinkOutcome(existing, AlreadyLinked: true, null);
            }

            if (request.Blocker.IsCard && Cycle(request.Card, request.Blocker.Target) is { } cycle)
            {
                return Refused($"Refused: this link would make a cycle of blocked cards: {cycle}.");
            }

            DateTimeOffset now = _clock.UtcNow;
            BlockerReading reading = Read(request.Blocker);
            BlockLink link = new(BlockLink.NewId(), request.Card, request.CardTitle, request.Blocker, request.MadeBySession, now,
                reason, LinkState.Open, null, null, [.. reading.Abandoned.Select(record => record.Key)], null);
            string blocker = Phrase(link);

            if (reading.AllMerged && reading.LastMerged is { } merged)
            {
                link = link with
                {
                    State = LinkState.Cleared,
                    ClosedUtc = now,
                    Closure = new LinkClosure(LinkCloser.Merge, merged.State.PullRequest.Url, null,
                        "already merged when the link was made: " + LinkTexts.MergeClosure(merged)),
                };
            }

            if (link.IsOpen && !link.Blocker.IsCard)
            {
                link = link with
                {
                    WatchAdded = await _watches.WatchAsync(link.Card, link.Blocker.Target, cancellationToken).ConfigureAwait(false),
                };
            }

            await PutAsync(link, cancellationToken).ConfigureAwait(false);
            await LogAsync(link, LogLinked, LinkTexts.Linked(link, blocker), cancellationToken).ConfigureAwait(false);

            if (link.Closure is { } closure)
            {
                await LogAsync(link, LogCleared, LinkTexts.Cleared(link, blocker, closure.Text), cancellationToken).ConfigureAwait(false);
            }

            TheseusLog.Information("Linked {Card} as blocked by {Blocker} ({Id}, {State})", link.Card, link.Blocker.Target, link.Id, link.State);

            return new LinkOutcome(link, AlreadyLinked: false, null);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Withdraws an open link. The owner may withdraw any; a session only one its own card's sessions made.</summary>
    public Task<LinkOutcome> WithdrawAsync(string id, LinkActor actor, CancellationToken cancellationToken) =>
        ChangeAsync(id, actor, cancellationToken, async (link, now) =>
        {
            if (!actor.IsOwner && !Same(link.Card, actor.Card!))
            {
                return Refused($"Link {link.Id} is on card {link.Card}, not on this session's card {actor.Card}.");
            }

            if (!actor.IsOwner && link.MadeBySession is null)
            {
                return Refused($"Link {link.Id} was made by the owner; only the owner can withdraw it.");
            }

            string by = actor.IsOwner ? "the owner" : $"session {actor.Session} of the card";
            BlockLink withdrawn = link with
            {
                State = LinkState.Withdrawn,
                ClosedUtc = now,
                Closure = new LinkClosure(actor.IsOwner ? LinkCloser.Owner : LinkCloser.Session, null, actor.Session, "withdrawn by " + by),
            };

            await PutAsync(withdrawn, cancellationToken).ConfigureAwait(false);
            await ReleaseWatchAsync(withdrawn, cancellationToken).ConfigureAwait(false);
            await LogAsync(withdrawn, LogWithdrawn, LinkTexts.Withdrawn(withdrawn, Phrase(withdrawn), by), cancellationToken).ConfigureAwait(false);

            return new LinkOutcome(withdrawn, false, null);
        });

    /// <summary>Clears an open link by hand. Only the owner may, and the blocked card is told as for a merge.</summary>
    public Task<LinkOutcome> ClearAsync(string id, LinkActor actor, CancellationToken cancellationToken) =>
        ChangeAsync(id, actor, cancellationToken, async (link, now) =>
        {
            if (!actor.IsOwner)
            {
                return Refused("Only the owner can clear a link by hand.");
            }

            string blocker = Phrase(link);
            BlockLink cleared = await ClosedAndToldAsync(link,
                new LinkClosure(LinkCloser.Owner, null, null, "cleared by the owner"),
                LinkTexts.OwnerCleared(blocker, StillOpen(link)), now, cancellationToken).ConfigureAwait(false);

            await LogAsync(cleared, LogCleared, LinkTexts.Cleared(cleared, blocker, cleared.Closure!.Text), cancellationToken).ConfigureAwait(false);

            return new LinkOutcome(cleared, false, null);
        });

    /// <summary>The handler for <see cref="IPullRequestFeed.Subscribe"/>. Settles the links whose blocker the fact is about.</summary>
    public async Task OnFactAsync(PullRequestFact fact, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fact);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            Upsert(fact.Record);

            if (fact.Kind is not (PullRequestFactKind.Merged or PullRequestFactKind.Abandoned))
            {
                return;
            }

            foreach (BlockLink link in Touched(fact.Record))
            {
                await SettleAsync(link, fact.Record, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Settles every open link against the ledger as it stands. Catches what no fact announces: a
    /// pull request first seen already merged, and a blocking card whose watch list changed.
    /// </summary>
    public async Task EvaluateAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<PullRequestRecord> records = await _feed.RecordsAsync(cancellationToken).ConfigureAwait(false);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            Merge(records);

            foreach (BlockLink link in _cards.Values.SelectMany(links => links).Where(link => link.IsOpen).ToList())
            {
                await SettleAsync(link, null, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<LinkSnapshot> SnapshotAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<PullRequestRecord> records = await _feed.RecordsAsync(cancellationToken).ConfigureAwait(false);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            Merge(records);

            return new LinkSnapshot([.. _cards.Values.SelectMany(links => links).Select(link => new LinkView(link, Read(link.Blocker), Holders(link), Watched(link)))]);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Forgets cards no longer on the board, whose folders went with them.</summary>
    public async Task RetainAsync(IReadOnlyCollection<string> cardKeys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cardKeys);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            HashSet<string> kept = new(cardKeys, StringComparer.OrdinalIgnoreCase);

            foreach (string gone in _cards.Keys.Where(key => !kept.Contains(key)).ToList())
            {
                _cards.Remove(gone);
            }

            Reindex();
        }
        finally
        {
            _turn.Release();
        }
    }

    private static LinkOutcome Refused(string refusal) => new(null, false, refusal);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string UrlKey(string url) => PullRequestUrl.Normalise(url).ToLowerInvariant();

    private async Task<LinkOutcome> ChangeAsync(
        string id, LinkActor actor, CancellationToken cancellationToken, Func<BlockLink, DateTimeOffset, Task<LinkOutcome>> change)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(actor);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);

            BlockLink? link = _cards.Values.SelectMany(links => links).FirstOrDefault(held => Same(held.Id, id.Trim()));

            if (link is null)
            {
                return Refused($"No link has the id '{id.Trim()}'.");
            }

            if (!link.IsOpen)
            {
                return Refused($"Link {link.Id} is already {link.State.ToString().ToLowerInvariant()}.");
            }

            return await change(link, _clock.UtcNow).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task SettleAsync(BlockLink link, PullRequestRecord? preferred, CancellationToken cancellationToken)
    {
        BlockerReading reading = Read(link.Blocker);

        if (reading.AllMerged)
        {
            PullRequestRecord last = preferred is { State.Status: PullRequestStatus.Merged }
                                     && reading.Records.Any(record => record.Key == preferred.Key)
                ? preferred
                : reading.LastMerged!;

            await ClearByMergeAsync(link, last, cancellationToken).ConfigureAwait(false);

            return;
        }

        foreach (PullRequestRecord abandoned in reading.Abandoned.Where(record => !link.AbandonedTold.Contains(record.Key, StringComparer.Ordinal)))
        {
            link = await TellAbandonedAsync(link, abandoned, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ClearByMergeAsync(BlockLink link, PullRequestRecord last, CancellationToken cancellationToken)
    {
        string blocker = Phrase(link);
        int stillOpen = StillOpen(link);
        string text = link.Blocker.IsCard
            ? LinkTexts.CardCleared(link.Blocker, last, stillOpen)
            : LinkTexts.PullRequestCleared(last, stillOpen);
        BlockLink cleared = await ClosedAndToldAsync(link,
            new LinkClosure(LinkCloser.Merge, last.State.PullRequest.Url, null, LinkTexts.MergeClosure(last)),
            text, _clock.UtcNow, cancellationToken).ConfigureAwait(false);

        await LogAsync(cleared, LogCleared, LinkTexts.Cleared(cleared, blocker, cleared.Closure!.Text), cancellationToken).ConfigureAwait(false);

        TheseusLog.Information("Cleared link {Id}: {Card} is no longer blocked by {Blocker}", link.Id, link.Card, link.Blocker.Target);
    }

    // The message is queued before the link is written: stopping between the two tells the card
    // twice on the next start, where writing first would lose the message without a trace.
    private async Task<BlockLink> ClosedAndToldAsync(
        BlockLink link, LinkClosure closure, string text, DateTimeOffset now, CancellationToken cancellationToken)
    {
        SessionMessage message = _kinds.Create(link.Card, null, ClearedKind, text, now, Lifetime);

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);

        BlockLink cleared = link with { State = LinkState.Cleared, ClosedUtc = now, Closure = closure, ClearedMessageId = message.Id };

        await PutAsync(cleared, cancellationToken).ConfigureAwait(false);
        await ReleaseWatchAsync(cleared, cancellationToken).ConfigureAwait(false);

        return cleared;
    }

    private async Task ReleaseWatchAsync(BlockLink closed, CancellationToken cancellationToken)
    {
        if (closed.WatchAdded)
        {
            await _watches.UnwatchAsync(closed.Card, closed.Blocker.Target, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<BlockLink> TellAbandonedAsync(BlockLink link, PullRequestRecord abandoned, CancellationToken cancellationToken)
    {
        string text = link.Blocker.IsCard
            ? LinkTexts.CardPullRequestAbandoned(link.Blocker, abandoned)
            : LinkTexts.PullRequestAbandoned(abandoned);
        DateTimeOffset now = _clock.UtcNow;

        await _mailbox.EnqueueAsync(_kinds.Create(link.Card, null, AbandonedKind, text, now, Lifetime), cancellationToken).ConfigureAwait(false);

        BlockLink told = link with { AbandonedTold = [.. link.AbandonedTold, abandoned.Key] };

        await PutAsync(told, cancellationToken).ConfigureAwait(false);
        await _log.AppendAsync(link.Card, new CardLogEntry(now, LogAbandoned, text, Holders(link).FirstOrDefault(), link.Id), cancellationToken)
            .ConfigureAwait(false);

        return told;
    }

    private int StillOpen(BlockLink link) => Links(link.Card).Count(other => other.IsOpen && other.Id != link.Id);

    private List<BlockLink> Links(string card) => _cards.TryGetValue(card, out List<BlockLink>? links) ? links : [];

    private string Phrase(BlockLink link) => LinkTexts.Blocker(link.Blocker, link.Blocker.IsCard ? null : RecordAt(link.Blocker.Target));

    private PullRequestRecord? RecordAt(string url) => _records.Values.FirstOrDefault(record => record.IsAt(url));

    private BlockerReading Read(LinkBlocker blocker)
    {
        if (!blocker.IsCard)
        {
            return RecordAt(blocker.Target) is { } record
                ? new BlockerReading([record], [])
                : new BlockerReading([], [blocker.Target]);
        }

        if (_watches.Find(blocker.Target) is not { } watch)
        {
            return new BlockerReading([], []);
        }

        return new BlockerReading(
            [.. _records.Values.Where(watch.Watches).OrderBy(record => record.Key, StringComparer.Ordinal)],
            [.. watch.PullRequests.Where(url => RecordAt(url) is null)]);
    }

    /// <summary>The cards holding a link's blocker: the blocking card, or every card watching the blocking pull request.</summary>
    private IReadOnlyList<string> Holders(BlockLink link)
    {
        if (link.Blocker.IsCard)
        {
            return [link.Blocker.Target];
        }

        PullRequestRecord? record = RecordAt(link.Blocker.Target);

        return
        [
            .. _watches.Cards
                .Where(watch => !Same(watch.Card, link.Card)
                                && (record is not null
                                    ? watch.Watches(record)
                                    : watch.PullRequests.Any(url => PullRequestUrl.Same(url, link.Blocker.Target))))
                .Select(watch => watch.Card),
        ];
    }

    private bool Watched(BlockLink link)
    {
        if (link.Blocker.IsCard)
        {
            return true;
        }

        PullRequestRecord? record = RecordAt(link.Blocker.Target);

        return _watches.Cards.Any(watch => record is not null
            ? watch.Watches(record)
            : watch.PullRequests.Any(url => PullRequestUrl.Same(url, link.Blocker.Target)));
    }

    private IEnumerable<BlockLink> Touched(PullRequestRecord record)
    {
        List<BlockLink> touched = [];

        foreach (string url in record.Urls)
        {
            if (_byPullRequest.TryGetValue(UrlKey(url), out List<BlockLink>? links))
            {
                touched.AddRange(links);
            }
        }

        foreach ((string blockerCard, List<BlockLink> links) in _byBlockerCard)
        {
            if (_watches.Find(blockerCard)?.Watches(record) == true)
            {
                touched.AddRange(links);
            }
        }

        return touched.DistinctBy(link => link.Id).ToList();
    }

    /// <summary>The cycle a new link from <paramref name="card"/> to <paramref name="blocker"/> would close, in words, or null.</summary>
    private string? Cycle(string card, string blocker)
    {
        Dictionary<string, string> cameFrom = new(StringComparer.OrdinalIgnoreCase) { [blocker] = card };
        Queue<string> next = new([blocker]);

        while (next.TryDequeue(out string? at))
        {
            foreach (BlockLink link in Links(at).Where(link => link.IsOpen && link.Blocker.IsCard))
            {
                string to = link.Blocker.Target;

                if (Same(to, card))
                {
                    List<string> path = [at];

                    while (!Same(path[^1], blocker))
                    {
                        path.Add(cameFrom[path[^1]]);
                    }

                    path.Reverse();

                    List<string> steps = [$"{card} is blocked by {blocker}"];

                    for (int index = 0; index < path.Count; index++)
                    {
                        string from = path[index];
                        string by = index + 1 < path.Count ? path[index + 1] : card;

                        steps.Add($"{from} is blocked by {by}");
                    }

                    return string.Join(", ", steps);
                }

                if (cameFrom.TryAdd(to, at))
                {
                    next.Enqueue(to);
                }
            }
        }

        return null;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return;
        }

        foreach (string card in await _data.CardsWithAsync(Section, cancellationToken).ConfigureAwait(false))
        {
            LinksCardData? read = await _data.ReadAsync<LinksCardData>(card, Section, cancellationToken).ConfigureAwait(false);

            _cards[card] = [.. read?.Links ?? []];
        }

        _loaded = true;
        Reindex();
    }

    private async Task PutAsync(BlockLink link, CancellationToken cancellationToken)
    {
        List<BlockLink> links = [.. Links(link.Card).Where(held => held.Id != link.Id), link];
        List<BlockLink> closed = [.. links.Where(held => !held.IsOpen).OrderByDescending(held => held.ClosedUtc)];
        List<BlockLink> kept = [.. links.Where(held => held.IsOpen || closed.IndexOf(held) < MaxClosedKept).OrderBy(held => held.MadeUtc)];

        await _data.WriteAsync(link.Card, Section, new LinksCardData(kept), cancellationToken).ConfigureAwait(false);

        _cards[link.Card] = kept;
        Reindex();
    }

    private async Task LogAsync(BlockLink link, string kind, string text, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> holders = Holders(link);
        DateTimeOffset now = _clock.UtcNow;

        await _log.AppendAsync(link.Card, new CardLogEntry(now, kind, text, holders.FirstOrDefault(), link.Id), cancellationToken)
            .ConfigureAwait(false);

        foreach (string holder in holders)
        {
            await _log.AppendAsync(holder, new CardLogEntry(now, kind, text, link.Card, link.Id), cancellationToken).ConfigureAwait(false);
        }
    }

    private void Reindex()
    {
        _byPullRequest.Clear();
        _byBlockerCard.Clear();

        foreach (BlockLink link in _cards.Values.SelectMany(links => links).Where(link => link.IsOpen))
        {
            Dictionary<string, List<BlockLink>> index = link.Blocker.IsCard ? _byBlockerCard : _byPullRequest;
            string key = link.Blocker.IsCard ? link.Blocker.Target : UrlKey(link.Blocker.Target);

            if (!index.TryGetValue(key, out List<BlockLink>? list))
            {
                list = [];
                index[key] = list;
            }

            list.Add(link);
        }
    }

    // A snapshot read before this turn may be older than a fact handled since; the newer state wins.
    private void Merge(IReadOnlyList<PullRequestRecord> records)
    {
        Dictionary<string, PullRequestRecord> fresh = new(StringComparer.Ordinal);

        foreach (PullRequestRecord record in records)
        {
            fresh[record.Key] = _records.TryGetValue(record.Key, out PullRequestRecord? held) && held.State.AtUtc > record.State.AtUtc
                ? held
                : record;
        }

        _records.Clear();

        foreach ((string key, PullRequestRecord record) in fresh)
        {
            _records[key] = record;
        }
    }

    private void Upsert(PullRequestRecord record) => _records[record.Key] = record;
}
