using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;

namespace Theseus.Core.Pack;

/// <summary>
/// Tells a card's running session when the card is moved into a lane that is a pack stage. The lane a
/// card was last seen in is kept in its card data, so a move is announced once, across restarts too;
/// the first sight of a card only records its lane. A card whose session is not running is told by
/// the opening of its next launch instead. Also says once, on its first pass, which stages match no lane.
/// </summary>
/// <param name="lanes">The board's lanes as configured now.</param>
public sealed class StageMoveParticipant(
    PackStages stages,
    ICardDataStore store,
    ISessionMailbox mailbox,
    MessageKinds kinds,
    Func<IReadOnlyList<string>> lanes) : IRefreshParticipant
{
    public const string Section = "pack-stage";

    public static readonly MessageKindInfo Kind = new("pack.stage", MessageUrgency.Normal, DeliverMidTurn: true);

    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private readonly Dictionary<string, string> _known = new(StringComparer.OrdinalIgnoreCase);
    private bool _checkedLanes;

    public string Name => "pack stages";

    public TimeSpan MinimumInterval => TimeSpan.FromSeconds(2);

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<string> board = BoardLanes.Sanitise(lanes());
        string? notice = _checkedLanes ? null : UnmatchedNotice(board);
        _checkedLanes = true;

        foreach (Workstream card in snapshot.Cards.Where(card => !card.IsArchived))
        {
            string lane = BoardLanes.Resolve(card.Column, board);
            string? previous = await PreviousLaneAsync(card.Key, cancellationToken).ConfigureAwait(false);

            if (previous is not null && BoardLanes.Same(previous, lane))
            {
                continue;
            }

            await store.WriteAsync(card.Key, Section, new StageLane(lane), cancellationToken).ConfigureAwait(false);
            _known[card.Key] = lane;

            if (previous is not null && stages.StageFor(lane) is { } stage && RunningSession(card, snapshot) is { } sessionId)
            {
                await mailbox.EnqueueAsync(
                    kinds.Create(card.Key, sessionId, Kind.Kind, stage.Line, snapshot.NowUtc, Lifetime), cancellationToken).ConfigureAwait(false);
                TheseusLog.Information("Told the session {Session} of {Card} that it moved into the stage {Stage}", sessionId, card.Key, stage.Name);
            }
        }

        return surface =>
        {
            if (notice is not null)
            {
                surface.Notice(notice);
            }
        };
    }

    private string? UnmatchedNotice(IReadOnlyList<string> board)
    {
        IReadOnlyList<string> unmatched = stages.Unmatched(board);

        if (unmatched.Count == 0)
        {
            return null;
        }

        string notice = $"The pack declares stages that are not lanes on the board: {string.Join(", ", unmatched)}. "
                        + "Cards cannot enter them until lanes of those names are added.";
        TheseusLog.Warning("{Notice}", notice);

        return notice;
    }

    private async Task<string?> PreviousLaneAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_known.TryGetValue(cardKey, out string? known))
        {
            return known;
        }

        StageLane? stored = await store.ReadAsync<StageLane>(cardKey, Section, cancellationToken).ConfigureAwait(false);

        if (stored is not null)
        {
            _known[cardKey] = stored.Lane;
        }

        return stored?.Lane;
    }

    private static string? RunningSession(Workstream card, BoardSnapshot snapshot) =>
        card.LastSessionId is { } sessionId
        && snapshot.Sessions.Any(live => string.Equals(live.SessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            ? sessionId
            : null;
}

/// <summary>The lane a card was in when the stage participant last looked.</summary>
public sealed record StageLane(string Lane);
