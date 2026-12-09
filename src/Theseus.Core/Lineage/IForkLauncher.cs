using Theseus.Core.Domain;

namespace Theseus.Core.Lineage;

/// <param name="SessionId">The session id chosen for the fork before its tab was started, or null when it was refused.</param>
public sealed record ForkLaunch(string? SessionId, string? Refusal);

/// <summary>
/// The one thing lineage needs of whatever opens tabs: start a card's session as a fork of another
/// session. Offered to features as a shared service.
/// </summary>
public interface IForkLauncher
{
    /// <summary>Why no fork can be started at all, or null.</summary>
    string? Impediment { get; }

    /// <summary>
    /// Does what the card needs done before it can be launched. Awaited off the UI thread, before
    /// <see cref="LaunchFork"/>.
    /// </summary>
    /// <returns>Why the fork is not started, or null when it may be.</returns>
    Task<string?> PrepareAsync(Workstream card, CancellationToken cancellationToken);

    /// <summary>
    /// Starts the card's session as a fork of <paramref name="parentSessionId"/> under a session id
    /// chosen before the tab opens. The card's working directory has to be the parent session's.
    /// Called on the thread the board launches from.
    /// </summary>
    ForkLaunch LaunchFork(Workstream card, string? planPath, string parentSessionId);
}

/// <summary>
/// Stands where the launcher would be when the composition root has not handed one to features.
/// Every fork is refused with that reason; nothing else is attempted in its place.
/// </summary>
public sealed class MissingForkLauncher : IForkLauncher
{
    public const string Reason =
        "The board cannot start a fork: its launch coordinator was not handed to the shared services at startup.";

    public string? Impediment => Reason;

    public Task<string?> PrepareAsync(Workstream card, CancellationToken cancellationToken) => Task.FromResult<string?>(Reason);

    public ForkLaunch LaunchFork(Workstream card, string? planPath, string parentSessionId) => new(null, Reason);
}
