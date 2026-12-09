using Theseus.Core.Events;

namespace Theseus.Core.Links;

/// <summary>What the ledger says of a blocker's pull requests.</summary>
/// <param name="Records">The blocker's pull requests the ledger knows.</param>
/// <param name="Unseen">Addresses the blocker names that no event source has reported yet.</param>
public sealed record BlockerReading(IReadOnlyList<PullRequestRecord> Records, IReadOnlyList<string> Unseen)
{
    /// <summary>At least one pull request, every one known, and every one merged.</summary>
    public bool AllMerged => Records.Count > 0 && Unseen.Count == 0 && Records.All(record => record.State.Status == PullRequestStatus.Merged);

    public IReadOnlyList<PullRequestRecord> Abandoned =>
        [.. Records.Where(record => record.State.Status == PullRequestStatus.Abandoned)];

    public PullRequestRecord? LastMerged => Records
        .Where(record => record.State.Status == PullRequestStatus.Merged)
        .MaxBy(record => record.StatusChangedUtc);
}

/// <param name="BlockingCards">The cards that hold the blocker: the blocking card, or every card watching the blocking pull request.</param>
/// <param name="Watched">Some card watches the blocking pull request, so an event source reports it. Always true for a blocking card.</param>
public sealed record LinkView(BlockLink Link, BlockerReading Reading, IReadOnlyList<string> BlockingCards, bool Watched = true)
{
    public bool BlockerAbandoned => Link.IsOpen && Reading.Abandoned.Count > 0;
}

/// <summary>Every link the book holds, each read against the ledger, at one moment.</summary>
public sealed record LinkSnapshot(IReadOnlyList<LinkView> Links)
{
    public IReadOnlyList<LinkView> OpenOn(string card) =>
        [.. Links.Where(view => view.Link.IsOpen && Same(view.Link.Card, card)).OrderBy(view => view.Link.MadeUtc)];

    /// <summary>Closed links of the card, most recently closed first.</summary>
    public IReadOnlyList<LinkView> ClosedOn(string card, DateTimeOffset since) =>
    [
        .. Links
            .Where(view => !view.Link.IsOpen && Same(view.Link.Card, card) && view.Link.ClosedUtc >= since)
            .OrderByDescending(view => view.Link.ClosedUtc),
    ];

    /// <summary>The open links this card holds the blocker of.</summary>
    public IReadOnlyList<LinkView> Blocks(string card) =>
        [.. Links.Where(view => view.Link.IsOpen && view.BlockingCards.Any(blocking => Same(blocking, card))).OrderBy(view => view.Link.MadeUtc)];

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
