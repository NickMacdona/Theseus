namespace Theseus.Core.Locks;

/// <summary>
/// The single route by which a lock changes hands. Every change is recorded in the card logs, and a
/// card that gains or loses a lock other than by its own call is told through its mailbox.
/// A refusal is an outcome with <see cref="LockOutcome.Refusal"/> set, never an exception.
/// </summary>
public interface ILocks
{
    /// <summary>The pack's lock names, in the pack's order. Empty when the pack defines none.</summary>
    IReadOnlyList<string> Names { get; }

    /// <exception cref="LockFileException">The state file cannot be read.</exception>
    Task<IReadOnlyList<LockState>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The names of the locks the card holds.</summary>
    Task<IReadOnlyList<string>> HeldByAsync(string cardKey, CancellationToken cancellationToken);

    /// <summary>Takes a free lock, or puts the card in its waiting list once. Never waits.</summary>
    Task<LockClaim> ClaimAsync(string name, LockCard card, string? sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Releases a lock the card holds, giving it to the first waiting card; for a card that only
    /// waits, takes it off the waiting list.
    /// </summary>
    Task<LockOutcome> ReleaseAsync(string name, string cardKey, CancellationToken cancellationToken);

    Task<LockOutcome> LeaveWaitingListAsync(string name, string cardKey, CancellationToken cancellationToken);

    /// <summary>The owner releases a lock, whoever holds it; it goes to the first waiting card.</summary>
    Task<LockOutcome> ReleaseByOwnerAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// The card was deleted from the board: releases every lock it holds, each going to its first
    /// waiting card as on any release, and takes it off every waiting list. Nothing is written to
    /// the deleted card's own log, whose folder goes with the card.
    /// </summary>
    /// <returns>One phrase per lock that changed, for the owner; empty when the card held and waited for nothing.</returns>
    Task<IReadOnlyList<string>> CardRemovedAsync(string cardKey, CancellationToken cancellationToken);

    /// <summary>The owner gives a lock to a card, which leaves the waiting list if it was in it.</summary>
    Task<LockOutcome> HandOverAsync(string name, LockCard to, CancellationToken cancellationToken);
}

public enum LockClaimResult
{
    Acquired,
    AlreadyHeld,
    Waiting,
}

/// <param name="Text">A sentence saying what happened, or why nothing did.</param>
/// <param name="After">The lock as it now stands; null when the name is unknown.</param>
public record LockOutcome(string Text, LockState? After, string? Refusal = null)
{
    public bool Succeeded => Refusal is null;

    public static LockOutcome Refused(string refusal, LockState? state = null) => new(refusal, state, refusal);
}

/// <param name="Position">The card's place in the waiting list, from 1, when <see cref="Result"/> is waiting; otherwise 0.</param>
public sealed record LockClaim(string Text, LockState? After, LockClaimResult Result, int Position, string? Refusal = null)
    : LockOutcome(Text, After, Refusal);
