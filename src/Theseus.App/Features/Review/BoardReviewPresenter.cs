using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Review;

namespace Theseus.App.Features.Review;

/// <param name="Views">Each card's board threads, for the badge.</param>
/// <param name="Apply">Sets the drawer and the open windows. Run on the UI thread.</param>
internal sealed record BoardGathered(IReadOnlyDictionary<string, BoardCardView> Views, Action Apply);

/// <summary>
/// Board review's share of a refresh, off the UI thread: each card's board threads for its badge,
/// the drawer's state for the card on show, and the threads of every open "Review changes" window.
/// Whether a thread's lines still stand is read only for the card on show and for open windows,
/// since that asks git.
/// </summary>
internal sealed class BoardReviewPresenter(
    BoardReviewService service,
    ISessionMailbox mailbox,
    BoardReviewSectionViewModel section,
    DiffWindows windows,
    Func<string> shownCard,
    TimeZoneInfo zone)
{
    /// <summary>How long what a card can diff is kept before it is asked again.</summary>
    public static readonly TimeSpan TargetKept = TimeSpan.FromSeconds(15);

    private readonly Dictionary<string, (DiffTarget Target, string WorkingDirectory, DateTimeOffset At)> _targets = new(StringComparer.OrdinalIgnoreCase);
    private volatile IReadOnlyDictionary<string, Workstream> _cards = new Dictionary<string, Workstream>();
    private volatile IReadOnlyDictionary<string, ReviewCardView> _host = new Dictionary<string, ReviewCardView>();

    public Workstream? Card(string key) => _cards.GetValueOrDefault(key);

    public ReviewCardView? Host(string key) => _host.GetValueOrDefault(key);

    public BoardQueue Queue(string card, DateTimeOffset now) => BoardQueue.Of(mailbox, card, now);

    /// <summary>Has each card's board threads read, so what is asked of them from memory afterwards can be answered.</summary>
    public async Task ReadAsync(IReadOnlyCollection<string> cards, CancellationToken cancellationToken)
    {
        foreach (string card in cards)
        {
            await service.ThreadsAsync(card, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <param name="host">What the watched pull requests report for each card, when the board reads any.</param>
    public async Task<BoardGathered> GatherAsync(BoardSnapshot snapshot, IReadOnlyList<ReviewCardView>? host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _cards = snapshot.Cards.ToDictionary(card => card.Key, StringComparer.OrdinalIgnoreCase);
        _host = (host ?? []).ToDictionary(view => view.Card, StringComparer.OrdinalIgnoreCase);

        string shown = shownCard();
        Dictionary<string, BoardCardView> views = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, BoardDrawerState> drawer = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards.Where(card => !card.IsArchived))
        {
            bool isShown = string.Equals(card.Key, shown, StringComparison.OrdinalIgnoreCase);
            BoardCardView view = await service
                .ViewAsync(card.Key, key => Queue(key, snapshot.NowUtc), withPositions: isShown, cancellationToken)
                .ConfigureAwait(false);

            views[card.Key] = view;

            if (isShown)
            {
                DiffTarget target = await TargetAsync(card, snapshot.NowUtc, cancellationToken).ConfigureAwait(false);

                drawer[card.Key] = new BoardDrawerState(BoardThreadItem.From(await LinkedAsync(view, cancellationToken).ConfigureAwait(false), zone),
                    target.CanDiff, target.Nothing ?? string.Empty, view.NotSent);
            }
        }

        List<(DiffReviewViewModel Window, DiffThreadsState State)> open = [];

        foreach (DiffReviewViewModel window in windows.Open)
        {
            open.Add((window, await window.ReadThreadsAsync(cancellationToken).ConfigureAwait(false)));
        }

        return new BoardGathered(views, () =>
        {
            section.Show(drawer);

            foreach ((DiffReviewViewModel window, DiffThreadsState state) in open)
            {
                window.Apply(state);
            }
        });
    }

    private async Task<BoardCardView> LinkedAsync(BoardCardView view, CancellationToken cancellationToken)
    {
        if (Host(view.Card) is not { } host || view.Threads.All(thread => thread.Mirror is null))
        {
            return view;
        }

        IReadOnlyList<BoardThread> kept = await service.ThreadsAsync(view.Card, cancellationToken).ConfigureAwait(false);

        return view with
        {
            Threads = [.. view.Threads.Select(thread => kept.FirstOrDefault(held => held.Id == thread.Id) is { } held
                ? thread with { HostThread = BoardHostLink.Find(held, host) }
                : thread)],
        };
    }

    private async Task<DiffTarget> TargetAsync(Workstream card, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_targets.TryGetValue(card.Key, out (DiffTarget Target, string WorkingDirectory, DateTimeOffset At) kept)
            && kept.WorkingDirectory == card.WorkingDirectory && now - kept.At < TargetKept && now >= kept.At)
        {
            return kept.Target;
        }

        DiffTarget target = await service.Diffs.TargetAsync(card, cancellationToken).ConfigureAwait(false);

        _targets[card.Key] = (target, card.WorkingDirectory, now);

        return target;
    }
}

/// <summary>Board review's refresh on a board that reads no pull requests: the badge and the drawer from board threads alone.</summary>
internal sealed class BoardReviewParticipant(BoardReviewPresenter presenter) : IRefreshParticipant
{
    public string Name => "board review threads";

    public TimeSpan MinimumInterval => ReviewParticipant.Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        BoardGathered gathered = await presenter.GatherAsync(snapshot, null, cancellationToken).ConfigureAwait(false);

        return surface =>
        {
            foreach ((string card, BoardCardView view) in gathered.Views)
            {
                if (view.NotSent > 0 || view.Unread > 0)
                {
                    surface.SetFacet(card, CardFacet.Badge(ReviewParticipant.BadgeSlot, ReviewParticipant.BadgeOrder, new ReviewBadge(0, false, view.NotSent, view.Unread)));
                }
                else
                {
                    surface.ClearFacet(card, ReviewParticipant.BadgeSlot);
                }
            }

            gathered.Apply();
        };
    }
}
