using System.Text.Json.Serialization;
using Theseus.Core.Events;

namespace Theseus.Core.Review;

/// <summary>What the board decided about one comment, or one resolution, for one card. Final once recorded.</summary>
public enum ReviewOutcome
{
    Delivered,
    SentBySession,
    SentByAnotherSession,
    BeforeWatching,
    NotFromOwner,

    /// <summary>A comment the board itself posted when it mirrored one of the card's board threads.</summary>
    MirroredFromBoard,
}

/// <param name="MessageId">The mailbox message that carried it, when one was sent.</param>
/// <param name="OtherCard">The card whose session sent it, for <see cref="ReviewOutcome.SentByAnotherSession"/>.</param>
public sealed record ReviewDecision(ReviewOutcome Outcome, DateTimeOffset AtUtc, string? MessageId, string? OtherCard = null);

public sealed class StoredReviewComment
{
    public int Id { get; set; }

    public string Author { get; set; } = string.Empty;

    public bool IsOwner { get; set; }

    public DateTimeOffset AtUtc { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>When the board first received it.</summary>
    public DateTimeOffset FirstSeenUtc { get; set; }

    /// <summary>By card key.</summary>
    public Dictionary<string, ReviewDecision> Decisions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class StoredReviewThread
{
    public int ThreadId { get; set; }

    public PullRequestThreadStatus Status { get; set; }

    public string? File { get; set; }

    public int? Line { get; set; }

    public string? Commit { get; set; }

    public DateTimeOffset FirstSeenUtc { get; set; }

    /// <summary>When the board saw it go from open to resolved; null when it is open or was resolved when first seen.</summary>
    public DateTimeOffset? ResolvedSeenUtc { get; set; }

    /// <summary>What was decided about the latest resolution, by card key.</summary>
    public Dictionary<string, ReviewDecision> Resolution { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<StoredReviewComment> Comments { get; set; } = [];
}

public sealed class StoredReviewPullRequest
{
    /// <summary>
    /// The pull request as the ledger keys it (repo plus id), once a state line has reported the
    /// address. Null until then, when the address alone identifies it.
    /// </summary>
    public string? Identity { get; set; }

    /// <summary>The address it was first reported under.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Every address its threads have been reported under.</summary>
    public List<string> Urls { get; set; } = [];

    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public DateTimeOffset FirstSeenUtc { get; set; }

    /// <summary>When a thread line last changed anything here.</summary>
    public DateTimeOffset LastChangedUtc { get; set; }

    public List<StoredReviewThread> Threads { get; set; } = [];

    [JsonIgnore]
    public string Key => Identity ?? ReviewThreadStore.KeyFor(Url);

    public bool IsAt(string url) => PullRequestUrl.Same(Url, url) || Urls.Any(known => PullRequestUrl.Same(known, url));
}
