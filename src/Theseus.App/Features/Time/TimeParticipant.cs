using Theseus.Core.AgentTime;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Time;

/// <summary>
/// Brings the measuring up to date off the UI thread, then shows it: a badge per card, the drawer
/// section of the card on show, and the side panel's range.
/// </summary>
internal sealed class TimeParticipant(AgentTimeService service, TimeSectionViewModel section, TimePanelViewModel panel)
    : IRefreshParticipant
{
    public const string BadgeSlot = "time.agent";

    public const int BadgeOrder = 60;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    public string Name => "time";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<CardTimeFigures> figures = await service.RefreshAsync(snapshot.Cards, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> failures = service.TakeFailures();
        TimePanelData? panelData = await panel.GatherAsync(cancellationToken).ConfigureAwait(false);

        Dictionary<string, CardTimeFigures> byCard = figures.ToDictionary(figure => figure.CardKey, StringComparer.OrdinalIgnoreCase);
        string? shown = section.ShownKey;

        return surface =>
        {
            foreach (Workstream card in snapshot.Cards)
            {
                if (byCard.TryGetValue(card.Key, out CardTimeFigures? figure) && TimeBadge.From(figure) is { } badge)
                {
                    surface.SetFacet(card.Key, CardFacet.Badge(BadgeSlot, BadgeOrder, badge));
                }
                else
                {
                    surface.ClearFacet(card.Key, BadgeSlot);
                }
            }

            if (shown is not null && byCard.TryGetValue(shown, out CardTimeFigures? onShow))
            {
                section.Apply(shown, onShow);
            }

            panel.Apply(panelData);

            foreach (string failure in failures)
            {
                surface.Notice(failure);
            }
        };
    }
}
