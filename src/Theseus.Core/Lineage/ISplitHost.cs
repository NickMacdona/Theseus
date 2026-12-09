using Theseus.Core.Domain;

namespace Theseus.Core.Lineage;

/// <summary>A card to make for one fork: the parent's lane, area, working directory and added directories, under its own title.</summary>
/// <param name="Role">The owner's role line, kept as the card's prompt so a later fresh start of the card still carries it.</param>
public sealed record ForkCardRequest(Workstream Parent, string Title, string Role);

/// <summary>What starting a fork's tab came to. A refusal has no session.</summary>
/// <param name="SessionId">The session id chosen for the fork before it started.</param>
/// <param name="LaunchId">The launch the session start receipt is filed under.</param>
public sealed record ForkStart(string? SessionId, string? LaunchId, string? Refusal)
{
    public static ForkStart Refused(string reason) => new(null, null, reason);
}

/// <summary>
/// The board's side of a split: making a card the way the board makes one, and starting a session
/// as a fork. The single seam between the split and whatever launches sessions.
/// </summary>
public interface ISplitHost
{
    /// <summary>Why no launch can be attempted at all, or null.</summary>
    string? Impediment { get; }

    /// <summary>Makes the card and returns it as the board now has it, with its unique key.</summary>
    Task<Workstream> CreateCardAsync(ForkCardRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Starts the card's session as a fork of <paramref name="parentSessionId"/>, in the card's
    /// working directory, and records the session on the card.
    /// </summary>
    Task<ForkStart> StartForkAsync(Workstream child, string parentSessionId, CancellationToken cancellationToken);

    /// <summary>Why a started fork is known to have failed, or null while nothing says so.</summary>
    Task<string?> FailureOfAsync(ForkStart start, CancellationToken cancellationToken);
}
