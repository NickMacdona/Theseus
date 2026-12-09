using Theseus.Core.Events;

namespace Theseus.Core.Review;

/// <summary>Where a comment stands for one card.</summary>
public enum ReviewDelivery
{
    /// <summary>Handed to one of the card's sessions.</summary>
    Delivered,

    /// <summary>Queued for the card's next session turn, or not yet judged.</summary>
    Waiting,

    SentBySession,

    SentByAnotherSession,

    /// <summary>It was already there when the card began watching.</summary>
    BeforeWatching,

    /// <summary>Not the owner's, and only the owner's comments are delivered.</summary>
    NotFromOwner,
}

public sealed record ReviewCommentView(
    int Id,
    string Author,
    bool IsOwner,
    DateTimeOffset AtUtc,
    string Text,
    ReviewDelivery Delivery,
    string? OtherCard)
{
    public static string Word(ReviewDelivery delivery, string? otherCard = null) => delivery switch
    {
        ReviewDelivery.Delivered => "delivered",
        ReviewDelivery.Waiting => "waiting",
        ReviewDelivery.SentBySession => "not delivered: sent by this card's session",
        ReviewDelivery.SentByAnotherSession => $"not delivered: sent by the session of card {otherCard}",
        ReviewDelivery.BeforeWatching => "not delivered: before watching began",
        _ => "not delivered: not from the owner",
    };
}

/// <summary>One thread as one card sees it. Equal when everything shown is equal, so an unchanged thread is not redrawn.</summary>
public sealed record ReviewThreadView(
    string PullRequestUrl,
    int PullRequestId,
    string Title,
    int ThreadId,
    PullRequestThreadStatus Status,
    string? File,
    int? Line,
    string? Commit,
    IReadOnlyList<ReviewCommentView> Comments)
{
    public bool Equals(ReviewThreadView? other) =>
        other is not null
        && PullRequestUrl == other.PullRequestUrl
        && PullRequestId == other.PullRequestId
        && Title == other.Title
        && ThreadId == other.ThreadId
        && Status == other.Status
        && File == other.File
        && Line == other.Line
        && Commit == other.Commit
        && Comments.SequenceEqual(other.Comments);

    public override int GetHashCode() => HashCode.Combine(PullRequestUrl, ThreadId, Status, Comments.Count);
}

public sealed record ReviewPullRequestView(string Url, int Id, string Title, IReadOnlyList<ReviewThreadView> Threads)
{
    public bool Equals(ReviewPullRequestView? other) =>
        other is not null && Url == other.Url && Id == other.Id && Title == other.Title && Threads.SequenceEqual(other.Threads);

    public override int GetHashCode() => HashCode.Combine(Url, Threads.Count);
}

/// <param name="OwnerWaiting">An owner's comment on one of its pull requests has not yet been handed to a session.</param>
public sealed record ReviewCardView(string Card, IReadOnlyList<ReviewPullRequestView> PullRequests, int OpenThreads, bool OwnerWaiting)
{
    public bool Equals(ReviewCardView? other) =>
        other is not null && Card == other.Card && OpenThreads == other.OpenThreads && OwnerWaiting == other.OwnerWaiting
        && PullRequests.SequenceEqual(other.PullRequests);

    public override int GetHashCode() => HashCode.Combine(Card, OpenThreads, OwnerWaiting);
}
