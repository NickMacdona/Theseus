namespace Theseus.Model.Locks;

/// <summary>
/// What anyone may be told about a ticket that is not theirs: everything the board shows, and never its token, which
/// only its own requester may hold (Nigel, 2026-12-01).
/// </summary>
/// <param name="Who">Who asked.</param>
/// <param name="Purpose">What for.</param>
/// <param name="Mode">What keeps it held once granted.</param>
/// <param name="RequestedUtc">When it joined the queue.</param>
/// <param name="GrantedUtc">When it was granted, or null while waiting.</param>
/// <param name="ProcessId">The Windows process holding it, once attached.</param>
/// <param name="WorkingDirectory">Where the work runs.</param>
/// <param name="Reason">Why it matters, as the requester put it.</param>
/// <param name="Claims">The resources it holds or waits for.</param>
/// <param name="Card">The card that asked.</param>
/// <param name="Commit">The repository's commit when it was asked for.</param>
/// <param name="Command">The command line it runs, as sent.</param>
/// <param name="Overtaken">How many later requests have been granted ahead of it.</param>
public sealed record LockHolder(
    string Who,
    string Purpose,
    HoldMode Mode,
    DateTimeOffset RequestedUtc,
    DateTimeOffset? GrantedUtc,
    int? ProcessId,
    string? WorkingDirectory,
    string? Reason,
    IReadOnlyList<ResourceClaim> Claims,
    string? Card,
    string? Commit,
    string? Command,
    int Overtaken);
