using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Locks;

/// <summary>What a card is told when a lock comes to it, or is taken from it, by someone else's hand.</summary>
public static class LockMessages
{
    /// <summary>The waiting card is usually idle and waiting for exactly this, so it is an interrupt.</summary>
    public const string GrantedKind = "lock.granted";

    public const string LostKind = "lock.lost";

    public static IReadOnlyList<MessageKindInfo> Kinds { get; } =
    [
        new(GrantedKind, MessageUrgency.Interrupt, DeliverMidTurn: true),
        new(LostKind, MessageUrgency.Normal, DeliverMidTurn: true),
    ];
}

public sealed class LockService : ILocks
{
    private enum ReleaseKind
    {
        Released,
        LeftWaitingList,
        NotHolder,
        Free,
    }

    private readonly LockStore _store;
    private readonly ICardLog _log;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ISystemClock _clock;
    private readonly TimeZoneInfo _zone;

    public LockService(LockStore store, ICardLog log, ISessionMailbox mailbox, MessageKinds kinds, ISystemClock clock, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(zone);

        _store = store;
        _log = log;
        _mailbox = mailbox;
        _kinds = kinds;
        _clock = clock;
        _zone = zone;
    }

    public IReadOnlyList<string> Names => _store.Names;

    public TimeZoneInfo Zone => _zone;

    public Task<IReadOnlyList<LockState>> ListAsync(CancellationToken cancellationToken) =>
        _store.Definitions.Count == 0 ? Task.FromResult<IReadOnlyList<LockState>>([]) : _store.ReadAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> HeldByAsync(string cardKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        return [.. (await ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(state => state.IsHeldBy(cardKey))
            .Select(state => state.Name)];
    }

    public async Task<LockClaim> ClaimAsync(string name, LockCard card, string? sessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (_store.Find(name) is not { } definition)
        {
            string unknown = LockText.Unknown(name, Names);

            return new LockClaim(unknown, null, LockClaimResult.Waiting, 0, unknown);
        }

        DateTimeOffset now = _clock.UtcNow;

        (LockState before, LockState after, LockClaimResult result) = await _store.ChangeAsync(definition.Name, state =>
        {
            if (state.IsHeldBy(card.Key))
            {
                return (state, LockClaimResult.AlreadyHeld);
            }

            if (state.Holder is null)
            {
                return (state with { Holder = new LockHolder(card.Key, card.Title, sessionId, now), Waiting = Without(state.Waiting, card.Key) },
                    LockClaimResult.Acquired);
            }

            return state.PositionOf(card.Key) > 0
                ? (state, LockClaimResult.Waiting)
                : (state with { Waiting = [.. state.Waiting, new LockWaiter(card.Key, card.Title, now)] }, LockClaimResult.Waiting);
        }, cancellationToken).ConfigureAwait(false);

        int position = after.PositionOf(card.Key);

        switch (result)
        {
            case LockClaimResult.Acquired:
                await LogAsync(card.Key, "lock.claimed", $"Claimed lock {after.Name}", null, cancellationToken).ConfigureAwait(false);

                return new LockClaim(LockText.Acquired(after.Name), after, result, 0);

            case LockClaimResult.AlreadyHeld:
                return new LockClaim(LockText.AlreadyHeld(after.Name, after.Holder!, now, _zone), after, result, 0);

            default:
                if (!ReferenceEquals(before, after))
                {
                    await LogAsync(card.Key, "lock.waiting",
                        $"Waiting for lock {after.Name} as number {position}, held by {LockText.Card(after.Holder!.CardKey, after.Holder.CardTitle)}",
                        after.Holder.CardKey, cancellationToken).ConfigureAwait(false);
                }

                return new LockClaim(LockText.Waiting(after.Name, after.Holder!, position, now, _zone), after, result, position);
        }
    }

    public async Task<LockOutcome> ReleaseAsync(string name, string cardKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        if (_store.Find(name) is not { } definition)
        {
            return LockOutcome.Refused(LockText.Unknown(name, Names));
        }

        DateTimeOffset now = _clock.UtcNow;

        (LockState before, LockState after, ReleaseKind kind) = await _store.ChangeAsync(definition.Name, state =>
        {
            if (state.IsHeldBy(cardKey))
            {
                return (Grant(state, now), ReleaseKind.Released);
            }

            if (state.PositionOf(cardKey) > 0)
            {
                return (state with { Waiting = Without(state.Waiting, cardKey) }, ReleaseKind.LeftWaitingList);
            }

            return (state, state.Holder is null ? ReleaseKind.Free : ReleaseKind.NotHolder);
        }, cancellationToken).ConfigureAwait(false);

        switch (kind)
        {
            case ReleaseKind.Released:
                await LogAsync(cardKey, "lock.released", $"Released lock {after.Name}", after.Holder?.CardKey, cancellationToken).ConfigureAwait(false);

                if (after.Holder is { } next)
                {
                    await GrantedAsync(next, LockText.GrantedOnRelease(after.Name, before.Holder!),
                        $"Lock {after.Name} came to this card from the waiting list, released by {LockText.Card(before.Holder!.CardKey, before.Holder.CardTitle)}",
                        before.Holder.CardKey, now, cancellationToken).ConfigureAwait(false);
                }

                return new LockOutcome(LockText.Released(after.Name, after.Holder), after);

            case ReleaseKind.LeftWaitingList:
                await LeftAsync(after.Name, cardKey, cancellationToken).ConfigureAwait(false);

                return new LockOutcome(LockText.LeftWaitingList(after.Name), after);

            case ReleaseKind.NotHolder:
                return LockOutcome.Refused(LockText.NotHeldByCard(after.Name, after.Holder!), after);

            default:
                return LockOutcome.Refused(LockText.NothingToRelease(after.Name), after);
        }
    }

    public async Task<IReadOnlyList<string>> CardRemovedAsync(string cardKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        List<string> changes = [];
        DateTimeOffset now = _clock.UtcNow;

        foreach (string name in Names)
        {
            (LockState before, LockState after, ReleaseKind kind) = await _store.ChangeAsync(name, state =>
            {
                if (state.IsHeldBy(cardKey))
                {
                    return (Grant(state, now), ReleaseKind.Released);
                }

                return state.PositionOf(cardKey) > 0
                    ? (state with { Waiting = Without(state.Waiting, cardKey) }, ReleaseKind.LeftWaitingList)
                    : (state, ReleaseKind.Free);
            }, cancellationToken).ConfigureAwait(false);

            if (kind == ReleaseKind.LeftWaitingList)
            {
                changes.Add($"left the waiting list of lock {after.Name}");
            }

            if (kind != ReleaseKind.Released)
            {
                continue;
            }

            LockHolder previous = before.Holder!;

            if (after.Holder is { } next)
            {
                await GrantedAsync(next, LockText.GrantedOnCardDeleted(after.Name, previous),
                    $"Lock {after.Name} came to this card from the waiting list when {LockText.Card(previous.CardKey, previous.CardTitle)}, which held it, was deleted",
                    previous.CardKey, now, cancellationToken).ConfigureAwait(false);
                changes.Add($"released lock {after.Name}, now held by {LockText.Card(next.CardKey, next.CardTitle)}");
            }
            else
            {
                changes.Add($"released lock {after.Name}, now free");
            }
        }

        if (changes.Count > 0)
        {
            TheseusLog.Information("The deleted card {Card} {Changes}", cardKey, string.Join("; ", changes));
        }

        return changes;
    }

    public async Task<LockOutcome> LeaveWaitingListAsync(string name, string cardKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        if (_store.Find(name) is not { } definition)
        {
            return LockOutcome.Refused(LockText.Unknown(name, Names));
        }

        (LockState _, LockState after, bool left) = await _store.ChangeAsync(definition.Name, state =>
                state.PositionOf(cardKey) > 0 ? (state with { Waiting = Without(state.Waiting, cardKey) }, true) : (state, false),
            cancellationToken).ConfigureAwait(false);

        if (!left)
        {
            return LockOutcome.Refused(LockText.NotWaiting(after.Name), after);
        }

        await LeftAsync(after.Name, cardKey, cancellationToken).ConfigureAwait(false);

        return new LockOutcome(LockText.LeftWaitingList(after.Name), after);
    }

    public async Task<LockOutcome> ReleaseByOwnerAsync(string name, CancellationToken cancellationToken)
    {
        if (_store.Find(name) is not { } definition)
        {
            return LockOutcome.Refused(LockText.Unknown(name, Names));
        }

        DateTimeOffset now = _clock.UtcNow;

        (LockState before, LockState after, bool released) = await _store.ChangeAsync(definition.Name,
            state => state.Holder is null ? (state, false) : (Grant(state, now), true), cancellationToken).ConfigureAwait(false);

        if (!released)
        {
            return LockOutcome.Refused(LockText.NothingToRelease(after.Name), after);
        }

        LockHolder previous = before.Holder!;

        await LogAsync(previous.CardKey, "lock.released", $"Lock {after.Name} was released by the owner", null, cancellationToken)
            .ConfigureAwait(false);
        await TellAsync(previous.CardKey, LockMessages.LostKind, LockText.LostOnOwnerRelease(after.Name), now, cancellationToken)
            .ConfigureAwait(false);

        if (after.Holder is { } next)
        {
            await GrantedAsync(next, LockText.GrantedOnOwnerRelease(after.Name, previous),
                $"Lock {after.Name} came to this card from the waiting list, released by the owner from {LockText.Card(previous.CardKey, previous.CardTitle)}",
                previous.CardKey, now, cancellationToken).ConfigureAwait(false);
        }

        return new LockOutcome(LockText.Released(after.Name, after.Holder), after);
    }

    public async Task<LockOutcome> HandOverAsync(string name, LockCard to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(to);

        if (_store.Find(name) is not { } definition)
        {
            return LockOutcome.Refused(LockText.Unknown(name, Names));
        }

        DateTimeOffset now = _clock.UtcNow;

        (LockState before, LockState after, bool handed) = await _store.ChangeAsync(definition.Name, state =>
                state.IsHeldBy(to.Key)
                    ? (state, false)
                    : (state with { Holder = new LockHolder(to.Key, to.Title, null, now), Waiting = Without(state.Waiting, to.Key) }, true),
            cancellationToken).ConfigureAwait(false);

        if (!handed)
        {
            return LockOutcome.Refused(LockText.AlreadyHolder(after.Name, to.Key), after);
        }

        if (before.Holder is { } previous)
        {
            await LogAsync(previous.CardKey, "lock.handed-over",
                $"Lock {after.Name} was handed over by the owner to {LockText.Card(to.Key, to.Title)}", to.Key, cancellationToken).ConfigureAwait(false);
            await TellAsync(previous.CardKey, LockMessages.LostKind, LockText.LostOnHandOver(after.Name, to), now, cancellationToken)
                .ConfigureAwait(false);
        }

        await GrantedAsync(after.Holder!, LockText.GrantedOnHandOver(after.Name),
            $"Lock {after.Name} was handed over to this card by the owner", before.Holder?.CardKey, now, cancellationToken).ConfigureAwait(false);

        return new LockOutcome(LockText.HandedOver(after.Name, to), after);
    }

    private static LockState Grant(LockState state, DateTimeOffset now) => state.Waiting.Count == 0
        ? state with { Holder = null }
        : state with
        {
            Holder = new LockHolder(state.Waiting[0].CardKey, state.Waiting[0].CardTitle, null, now),
            Waiting = [.. state.Waiting.Skip(1)],
        };

    private static IReadOnlyList<LockWaiter> Without(IReadOnlyList<LockWaiter> waiting, string cardKey) =>
        [.. waiting.Where(waiter => !LockCard.SameKey(waiter.CardKey, cardKey))];

    private async Task GrantedAsync(
        LockHolder to, string message, string logText, string? relatedCard, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await LogAsync(to.CardKey, "lock.granted", logText, relatedCard, cancellationToken).ConfigureAwait(false);
        await TellAsync(to.CardKey, LockMessages.GrantedKind, message, now, cancellationToken).ConfigureAwait(false);
    }

    private Task LeftAsync(string name, string cardKey, CancellationToken cancellationToken) =>
        LogAsync(cardKey, "lock.left-waiting-list", $"Left the waiting list of lock {name}", null, cancellationToken);

    private Task TellAsync(string cardKey, string kind, string text, DateTimeOffset now, CancellationToken cancellationToken) =>
        _mailbox.EnqueueAsync(_kinds.Create(cardKey, null, kind, text, now), cancellationToken);

    private Task LogAsync(string cardKey, string kind, string text, string? relatedCard, CancellationToken cancellationToken) =>
        _log.AppendAsync(cardKey, new CardLogEntry(_clock.UtcNow, kind, text, relatedCard, null), cancellationToken);
}
