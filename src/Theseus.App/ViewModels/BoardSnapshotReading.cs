using Theseus.Model.Domain;
using Theseus.Model.Stopping;

namespace Theseus.App.ViewModels;

/// <summary>
/// The board as sessions are told it: the shown cards taken as they stand on the window's thread, and the cards not
/// shown, whose handover notes are found when it is read, on any thread.
/// </summary>
public sealed class BoardSnapshotReading
{
    private readonly IReadOnlyList<BoardSnapshotCard> _shown;
    private readonly IReadOnlyList<Workstream> _hidden;
    private readonly DateTimeOffset _taken;

    /// <summary>Takes the shown cards with their handover notes, and every workstream the board holds.</summary>
    public BoardSnapshotReading(IReadOnlyDictionary<WorkstreamCardViewModel, string> handoffs, IEnumerable<Workstream> all,
        Func<Workstream, string?> writerProject, DateTimeOffset taken)
    {
        HashSet<string> shown = handoffs.Keys.Select(card => card.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _shown =
        [
            .. handoffs.Select(entry => new BoardSnapshotCard(entry.Key.Workstream, entry.Value,
                entry.Key.Lifecycle, entry.Key.IsLive, entry.Key.IsInLastStage, entry.Key.LastStartedUtc, entry.Key.LastRunCrashed)
            {
                StopLine = entry.Key.StopReason?.Line,
                ProjectOfRole = entry.Key.Workstream.Role == WorkstreamRole.ScenarioWriter ? writerProject(entry.Key.Workstream) : null,
            }),
        ];
        _hidden = [.. all.Where(workstream => !shown.Contains(workstream.Key))];
        _taken = taken;
    }

    /// <summary>The whole snapshot, with the handover notes of the cards not shown found now.</summary>
    public BoardSnapshot Read() => new(
    [
        .. _shown,
        .. _hidden.Select(workstream => new BoardSnapshotCard(workstream, HandoffPath.For(workstream), SessionLifecycle.NotStarted, false, false, null, false)),
    ],
    _taken);
}
