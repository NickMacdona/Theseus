using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Liveness;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.App.Features.Liveness;

/// <summary>
/// Ticks the sleep watch and records what it found before judging anything, so a refresh straight
/// after the lid opens already knows the machine slept; then applies the quiet rules to every card
/// with a live session and sets its line, the drawer section and the notices. Reads only what the
/// transcript follower already delivered, the sleep log in memory, and a card's own data once.
/// </summary>
internal sealed class LivenessParticipant(
    SleepWatch watch,
    Action start,
    LivenessBoard board,
    ActivitySectionViewModel section) : IRefreshParticipant
{
    public const string Slot = "liveness.line";

    public const int LineOrder = 10;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    public string Name => "liveness";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        start();
        watch.Tick();
        IReadOnlyList<string> sleeps = await watch.FlushAsync(cancellationToken).ConfigureAwait(false);

        HashSet<string> watched = new(
            snapshot.Cards.Select(card => card.LastSessionId).OfType<string>().Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.OrdinalIgnoreCase);
        List<LivenessCard> live = [.. snapshot.Cards.Select(card => Live(card, snapshot.Sessions)).OfType<LivenessCard>()];

        LivenessReport report = await board.EvaluateAsync(live, watched, cancellationToken).ConfigureAwait(false);
        Dictionary<string, CardLiveness> byCard = report.Cards.ToDictionary(card => card.CardKey, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ActivityDetail> details = report.Cards.ToDictionary(
            card => card.CardKey, LivenessView.Detail, StringComparer.OrdinalIgnoreCase);
        List<string> keys = [.. snapshot.Cards.Select(card => card.Key)];

        return surface =>
        {
            foreach (string key in keys)
            {
                if (byCard.TryGetValue(key, out CardLiveness? card))
                {
                    surface.SetFacet(key, CardFacet.Line(Slot, LineOrder, LivenessView.Line(card)));
                }
                else
                {
                    surface.ClearFacet(key, Slot);
                }
            }

            section.Show(details);

            foreach (string notice in sleeps.Concat(report.Notices))
            {
                surface.Notice(notice);
            }
        };
    }

    private static LivenessCard? Live(Workstream card, IReadOnlyList<LiveSession> sessions)
    {
        if (card.IsArchived || string.IsNullOrWhiteSpace(card.LastSessionId))
        {
            return null;
        }

        List<LiveSession> matching = [.. sessions.Where(session =>
            string.Equals(session.SessionId, card.LastSessionId, StringComparison.OrdinalIgnoreCase))];

        return matching.Count == 0
            ? null
            : new LivenessCard(card.Key, card.Title, card.LastSessionId,
                matching.Any(session => string.Equals(session.Status?.Trim(), "busy", StringComparison.OrdinalIgnoreCase)));
    }
}
