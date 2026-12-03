using Theseus.App.Services;
using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Reporting;
using Theseus.Model.Worktrees;

namespace Theseus.App.ViewModels;

/// <summary>
/// The morning standup (1.10): the board's part is what it shows now, each card's state and its piece's stage, taken on
/// the board's thread; the records are read off it by <see cref="StandupRecordsReader"/>.
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly Dictionary<string, string> _standupStages = new(StringComparer.OrdinalIgnoreCase);
    private StandupRecordsReader? _standupReader;

    /// <summary>The morning standup window.</summary>
    public StandupViewModel Standup { get; private set; } = null!;

    /// <summary>Gives the standup the books the app keeps outside the board.</summary>
    public void UseStandupRecords(LinkBook links, WorkLog work)
    {
        _standupReader = new StandupRecordsReader(new GitProcess(), WorkItems, links, _stores.CardEvents, _stores.OwnerEvents, work,
            () => PieceEvents?.Read() ?? []);
    }

    private void MakeStandup() =>
        Standup = new StandupViewModel(day =>
        {
            StandupSnapshot snapshot = StandupSnapshotNow();
            StandupRecordsReader? reader = _standupReader;
            DateTimeOffset now = _clock.UtcNow.ToLocalTime();

            return () => reader is null
                ? new StandupReport(StandupDay.For(day, now, TimeZoneInfo.Local), TimeZoneInfo.Local, [],
                    [new StandupLine("This Theseus keeps no records for a standup.", "Theseus")])
                : reader.Read(snapshot, day, now, TimeZoneInfo.Local);
        }, StandupDesktop.Actions, () => _clock.UtcNow.ToLocalTime());

    /// <summary>Forgets the stages read last time, so a card no longer on a current piece shows none.</summary>
    private void ForgetStandupStages() => _standupStages.Clear();

    /// <summary>Remembers the stage each current piece's card is at, as the project view shows it.</summary>
    private void RememberStandupStages(IReadOnlyList<PieceOfWork> pieces)
    {
        foreach (PieceOfWork? piece in pieces.Where(piece => piece.IsCurrentPiece))
        {
            StageNode? stage = piece.Stages.FirstOrDefault(each => each.State is StageNodeState.WaitingOnYou or StageNodeState.Busy
                            or StageNodeState.Stuck or StageNodeState.HoldoutsNotRun or StageNodeState.ToDo)
                        ?? piece.Stages.LastOrDefault();

            if (stage is not null)
            {
                _standupStages[piece.CardKey] = stage.Name;
            }
        }
    }

    private StandupSnapshot StandupSnapshotNow()
    {
        List<StandupCardSource> cards = [.. Board.Cards.Select(card => new StandupCardSource(card.Workstream, card.Repos,
            [.. card.StatusItems.Select(row => (row.Id, row.Url, row.Display))],
            StandupState(card), _standupStages.GetValueOrDefault(card.Key), card.Question?.Text))];
        HashSet<string> shown = cards.Select(card => card.Workstream.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        cards.AddRange(Board.ArchivedWorkstreams.Where(workstream => !shown.Contains(workstream.Key))
            .Select(workstream => new StandupCardSource(workstream, null, [], "archived",
                _standupStages.GetValueOrDefault(workstream.Key), null)));

        return new StandupSnapshot(cards, [.. _projectReads.Current], MemberOf, _settings.Read().JiraBaseUrl);
    }

    private static string? StandupState(WorkstreamCardViewModel card) => card.IsPaused
        ? "paused"
        : card.Lifecycle switch
        {
            SessionLifecycle.Running or SessionLifecycle.Launching => "running",
            SessionLifecycle.Idle => "idle",
            SessionLifecycle.NeedsAttention => "waiting for you",
            SessionLifecycle.Ended => "stopped",
            _ => null,
        };
}
