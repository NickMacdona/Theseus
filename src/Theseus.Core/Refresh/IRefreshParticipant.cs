namespace Theseus.Core.Refresh;

/// <summary>
/// A feature's share of a board refresh. Gathering runs off the UI thread and may do I/O; what it
/// returns is applied on the UI thread and must only touch the surface it is handed.
/// </summary>
public interface IRefreshParticipant
{
    /// <summary>Names the participant in the log and in the notice shown when it fails.</summary>
    string Name { get; }

    /// <summary>The least time between two gathers. Zero gathers on every refresh.</summary>
    TimeSpan MinimumInterval { get; }

    Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken);
}
