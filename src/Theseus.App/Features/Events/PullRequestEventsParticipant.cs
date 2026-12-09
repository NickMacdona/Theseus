using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Events;

/// <summary>
/// The Events feature's share of a refresh. Off the UI thread it rebuilds the watch list from the
/// board (which tells the event sources only when the list differs) and reads the ledger; on it, it
/// sets each card's badges, the drawer section and the sources panel. Event sources are started by
/// the first gather, so they start with the board's real watch list. Reading what a source sends
/// happens on the source's own loop, never here.
/// </summary>
internal sealed class PullRequestEventsParticipant(
    WatchListBuilder builder,
    WatchBook book,
    IPullRequestFeed feed,
    EventSourceHost host,
    PullRequestsSectionViewModel section,
    EventSourcesPanelViewModel panel,
    TimeZoneInfo zone) : IRefreshParticipant
{
    public const int MaxBadges = 4;

    public const int BadgeOrder = 200;

    public const string MoreSlot = "events.pr.more";

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, EventSourceState> _noticed = new(StringComparer.Ordinal);

    public string Name => "pull request events";

    public TimeSpan MinimumInterval => Interval;

    public static string Slot(int index) => $"events.pr.{index}";

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        book.Replace(await builder.BuildAsync(snapshot.Cards, cancellationToken).ConfigureAwait(false));
        host.Start();

        IReadOnlyList<PullRequestRecord> records = await feed.RecordsAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, IReadOnlyList<object>> badges = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, IReadOnlyList<PullRequestDetail>> details = new(StringComparer.OrdinalIgnoreCase);

        foreach (CardWatch card in book.Cards)
        {
            List<PullRequestRecord> watched =
            [
                .. records
                    .Where(card.Watches)
                    .OrderBy(record => record.State.Status == PullRequestStatus.Active ? 0 : 1)
                    .ThenBy(record => record.State.PullRequest.Id),
            ];

            List<object> chips = [.. watched.Take(MaxBadges).Select(PullRequestView.Badge)];

            if (watched.Count > MaxBadges)
            {
                chips.Add(new PullRequestOverflowBadge(watched.Count - MaxBadges));
            }

            badges[card.Card] = chips;
            details[card.Card] =
            [
                .. watched.Select(record => PullRequestView.Detail(record, zone)),
                .. card.PullRequests
                    .Where(url => !records.Any(record => record.IsAt(url)))
                    .Select(PullRequestView.NotSeen),
            ];
        }

        IReadOnlyList<EventSourceStatus> statuses = host.Statuses;
        IReadOnlyList<string> cards = [.. snapshot.Cards.Select(card => card.Key)];

        return surface => Apply(surface, cards, badges, details, statuses);
    }

    private void Apply(
        IBoardSurface surface,
        IReadOnlyList<string> cards,
        Dictionary<string, IReadOnlyList<object>> badges,
        Dictionary<string, IReadOnlyList<PullRequestDetail>> details,
        IReadOnlyList<EventSourceStatus> statuses)
    {
        foreach (string card in cards)
        {
            IReadOnlyList<object> chips = badges.TryGetValue(card, out IReadOnlyList<object>? found) ? found : [];
            object? more = chips.OfType<PullRequestOverflowBadge>().FirstOrDefault();

            for (int index = 0; index < MaxBadges; index++)
            {
                if (index < chips.Count && chips[index] is PullRequestBadge badge)
                {
                    surface.SetFacet(card, CardFacet.Badge(Slot(index), BadgeOrder + index, badge));
                }
                else
                {
                    surface.ClearFacet(card, Slot(index));
                }
            }

            if (more is not null)
            {
                surface.SetFacet(card, CardFacet.Badge(MoreSlot, BadgeOrder + MaxBadges, more));
            }
            else
            {
                surface.ClearFacet(card, MoreSlot);
            }
        }

        section.Show(details);
        panel.Show(statuses);

        foreach (EventSourceStatus status in statuses)
        {
            bool known = _noticed.TryGetValue(status.Source, out EventSourceState before);

            _noticed[status.Source] = status.State;

            // A source that simply started is not news; one that stopped being well, or is well again, is.
            if ((known && before != status.State)
                || (!known && status.State is not (EventSourceState.Running or EventSourceState.NotStarted)))
            {
                surface.Notice($"Event source {status.Source} is {EventSourcesPanelViewModel.Word(status.State).ToLowerInvariant()}. {status.Message}");
            }
        }
    }
}
