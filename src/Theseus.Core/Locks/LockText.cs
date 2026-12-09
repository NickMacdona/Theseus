using System.Globalization;

namespace Theseus.Core.Locks;

/// <summary>Every sentence the lock feature says, to a session, to the owner or in a card's log. Each is a fact.</summary>
public static class LockText
{
    /// <summary>A local clock time on the day of <paramref name="nowUtc"/>, else a local date and time.</summary>
    public static string When(DateTimeOffset atUtc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        DateTimeOffset local = TimeZoneInfo.ConvertTime(atUtc, zone);

        return local.Date == TimeZoneInfo.ConvertTime(nowUtc, zone).Date
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    public const int MaxTitleLength = 120;

    public static string Card(string key, string title) => $"card \"{Title(title)}\" ({key})";

    /// <summary>Keeps a message well inside the mailbox's length limit whatever a card is called.</summary>
    public static string Title(string title) => title.Length <= MaxTitleLength ? title : $"{title[..(MaxTitleLength - 3)]}...";

    public static string Unknown(string? name, IReadOnlyList<string> known) => known.Count == 0
        ? $"There is no lock named \"{name}\". No locks are defined."
        : $"There is no lock named \"{name}\". The locks are: {string.Join(", ", known)}.";

    public static string HeldBy(LockHolder holder, DateTimeOffset nowUtc, TimeZoneInfo zone) =>
        $"held by {Card(holder.CardKey, holder.CardTitle)} since {When(holder.SinceUtc, nowUtc, zone)}";

    public static string Acquired(string name) => $"Lock {name} is now held by this card.";

    public static string AlreadyHeld(string name, LockHolder holder, DateTimeOffset nowUtc, TimeZoneInfo zone) =>
        $"Lock {name} is already held by this card (since {When(holder.SinceUtc, nowUtc, zone)}).";

    public static string Waiting(string name, LockHolder holder, int position, DateTimeOffset nowUtc, TimeZoneInfo zone) =>
        $"Lock {name} is {HeldBy(holder, nowUtc, zone)}; this card is number {position} in the waiting list.";

    public static string Released(string name, LockHolder? next) => next is null
        ? $"Lock {name} is released and is free."
        : $"Lock {name} is released; it is now held by {Card(next.CardKey, next.CardTitle)}, the first in its waiting list.";

    public static string LeftWaitingList(string name) => $"This card has left the waiting list of lock {name}; it did not hold the lock.";

    public static string NotHeldByCard(string name, LockHolder holder) =>
        $"Lock {name} is held by {Card(holder.CardKey, holder.CardTitle)}, not by this card; only the holding card or the owner can release it.";

    public static string NothingToRelease(string name) => $"Lock {name} is free; there is nothing to release.";

    public static string NotWaiting(string name) => $"This card is not in the waiting list of lock {name}.";

    public static string AlreadyHolder(string name, string cardKey) => $"Lock {name} is already held by card {cardKey}.";

    public static string HandedOver(string name, LockCard to) => $"Lock {name} is now held by {Card(to.Key, to.Title)}.";

    public static string GrantedOnRelease(string name, LockHolder releasedBy) =>
        $"Lock {name} is now held by this card (released by card \"{Title(releasedBy.CardTitle)}\").";

    public static string GrantedOnCardDeleted(string name, LockHolder heldBy) =>
        $"Lock {name} is now held by this card (card \"{Title(heldBy.CardTitle)}\", which held it, was deleted).";

    public static string GrantedOnOwnerRelease(string name, LockHolder releasedFrom) =>
        $"Lock {name} is now held by this card (released by the owner from card \"{Title(releasedFrom.CardTitle)}\").";

    public static string GrantedOnHandOver(string name) => $"Lock {name} is now held by this card (handed over by the owner).";

    public static string LostOnHandOver(string name, LockCard to) =>
        $"Lock {name} is no longer held by this card (handed over by the owner to card \"{Title(to.Title)}\").";

    public static string LostOnOwnerRelease(string name) => $"Lock {name} is no longer held by this card (released by the owner).";

    public static string GuardNotACard(string name) =>
        $"Lock {name} protects this command, and this session is not a card of this board, so it cannot hold the lock.";

    public static string GuardStateUnreadable(string name, string why) =>
        $"Lock {name} protects this command, and its state cannot be read ({why}), so the command is refused.";

    public static string GuardHeldByOther(string name, LockHolder holder, DateTimeOffset nowUtc, TimeZoneInfo zone) =>
        $"Lock {name} is {HeldBy(holder, nowUtc, zone)}; this card does not hold it.";

    public static string GuardFree(string name) => $"Lock {name} is free; this card has not claimed it.";
}
