using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Review;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Review;

/// <summary>
/// The review feature's share of a refresh, all off the UI thread: takes which card watches which
/// pull request from the board's watch list, reads the cards' transcripts up to now when something
/// waits to be judged (so a session's own reply is recognised however recently it was sent), delivers what qualifies,
/// and returns the badges and the drawer section to set on the UI thread.
/// </summary>
internal sealed class ReviewParticipant(
    ICardWatchList watchList,
    IPullRequestFeed feed,
    ReviewService service,
    ITranscriptFollower transcripts,
    ReviewCardLedger ledger,
    ISessionMailbox mailbox,
    ReviewSectionViewModel section,
    TimeZoneInfo zone,
    BoardReviewPresenter? board = null) : IRefreshParticipant
{
    public const string BadgeSlot = "review.threads";

    public const int BadgeOrder = 190;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    public string Name => "review threads";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        List<string> cards = [.. snapshot.Cards.Where(card => !card.IsArchived).Select(card => card.Key)];
        await watchList.RefreshAsync(snapshot.Cards, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<CardWatch> watches = watchList.Cards;
        IReadOnlyList<PullRequestRecord> records = await feed.RecordsAsync(cancellationToken).ConfigureAwait(false);
        string? notice = null;

        await service.UpdateWatchersAsync(watches, records, cards, cancellationToken).ConfigureAwait(false);

        if (await service.NeedsJudgementAsync(cancellationToken).ConfigureAwait(false))
        {
            notice = await CatchUpAsync(cancellationToken).ConfigureAwait(false);
        }

        // The board's threads are read before the host's comments are judged, so a comment the board mirrored is known as one.
        if (board is not null)
        {
            await board.ReadAsync(cards, cancellationToken).ConfigureAwait(false);
        }

        await service.DeliverAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyList<ReviewCardView> views = await service
            .ViewsAsync(cards, card => ReviewQueue.Of(mailbox, card, snapshot.NowUtc), cancellationToken)
            .ConfigureAwait(false);
        BoardGathered? gathered = board is null ? null : await board.GatherAsync(snapshot, views, cancellationToken).ConfigureAwait(false);
        Dictionary<string, IReadOnlyList<object>> items = new(StringComparer.OrdinalIgnoreCase);

        foreach (ReviewCardView view in views)
        {
            items[view.Card] = ReviewThreadItem.From(view.PullRequests, zone);
        }

        return surface =>
        {
            foreach (ReviewCardView view in views)
            {
                BoardCardView? own = gathered?.Views.GetValueOrDefault(view.Card);

                if (view.OpenThreads > 0 || view.OwnerWaiting || own is { NotSent: > 0 } or { Unread: > 0 })
                {
                    surface.SetFacet(view.Card, CardFacet.Badge(BadgeSlot, BadgeOrder,
                        new ReviewBadge(view.OpenThreads, view.OwnerWaiting, own?.NotSent ?? 0, own?.Unread ?? 0)));
                }
                else
                {
                    surface.ClearFacet(view.Card, BadgeSlot);
                }
            }

            section.Show(items);
            gathered?.Apply();

            if (notice is not null)
            {
                surface.Notice(notice);
            }
        };
    }

    // The transcript pump runs alongside this gather, so it may not yet have read a reply the
    // session sent moments before its echo arrived. A pass of our own first settles that.
    private async Task<string?> CatchUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            await transcripts.PumpAsync(cancellationToken).ConfigureAwait(false);

            return null;
        }
        catch (TranscriptObserverException exception) when (exception.Failures.All(failure => !ReferenceEquals(failure.Observer, ledger)))
        {
            return "Some transcript lines were not processed. " + string.Join("; ", exception.Failures
                .Select(failure => $"{failure.Observer.GetType().Name}: {failure.Exception.Message}")
                .Distinct());
        }
    }
}
