using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Events;

/// <summary>
/// Sends each fact to every card that watches its pull request: one message in the card's mailbox
/// and one entry in the card's log. A card is sent each derivation of a fact once (its
/// <see cref="PullRequestFact.DedupeKey"/>), however often it is handed over and whether or not the
/// application restarted between; a fact that became true again is a new derivation and is sent.
/// </summary>
public sealed class PullRequestFactRouter
{
    public const string MergedKind = "events.pr-merged";

    public const string AbandonedKind = "events.pr-abandoned";

    public const string TargetMovedKind = "events.target-moved";

    public const string ChecksKind = "events.checks";

    public const string LogKind = "event";

    /// <summary>How long a fact waits for a session of the card to take a turn before it is set aside as expired.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public static readonly IReadOnlyList<MessageKindInfo> Kinds =
    [
        new(MergedKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(AbandonedKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(TargetMovedKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(ChecksKind, MessageUrgency.Normal, DeliverMidTurn: true),
    ];

    private readonly WatchBook _book;
    private readonly CardWatchStore _store;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ICardLog _log;
    private readonly ISystemClock _clock;

    public PullRequestFactRouter(
        WatchBook book, CardWatchStore store, ISessionMailbox mailbox, MessageKinds kinds, ICardLog log, ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(clock);

        _book = book;
        _store = store;
        _mailbox = mailbox;
        _kinds = kinds;
        _log = log;
        _clock = clock;
    }

    /// <summary>A conflict travels as a checks message: it stops the pull request merging, as a failed check does.</summary>
    public static string KindFor(PullRequestFactKind fact) => fact switch
    {
        PullRequestFactKind.Merged => MergedKind,
        PullRequestFactKind.Abandoned => AbandonedKind,
        PullRequestFactKind.TargetMoved => TargetMovedKind,
        _ => ChecksKind,
    };

    /// <summary>The handler to pass to <see cref="IPullRequestFeed.Subscribe"/>.</summary>
    public async Task RouteAsync(PullRequestFact fact, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fact);

        string text = fact.Text();

        foreach (string card in _book.CardsWatching(fact.Record))
        {
            if (await _store.HasSentAsync(card, fact.DedupeKey, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            DateTimeOffset now = _clock.UtcNow;

            await _mailbox
                .EnqueueAsync(_kinds.Create(card, null, KindFor(fact.Kind), text, now, Lifetime), cancellationToken)
                .ConfigureAwait(false);

            // Marked after the message is queued: stopping between the two repeats one message on
            // the next start, where marking first would lose it without a trace.
            await _store.MarkSentAsync(card, fact.DedupeKey, cancellationToken).ConfigureAwait(false);

            await _log
                .AppendAsync(card, new CardLogEntry(now, LogKind, text, null, fact.State.PullRequest.Url), cancellationToken)
                .ConfigureAwait(false);

            TheseusLog.Information("Sent {Card} the fact {Fact}", card, fact.DedupeKey);
        }
    }
}
