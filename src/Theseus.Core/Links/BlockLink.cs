using System.Text.Json.Serialization;
using Theseus.Core.Events;

namespace Theseus.Core.Links;

public enum BlockerKind
{
    PullRequest,
    Card,
}

public enum LinkState
{
    Open,
    Cleared,
    Withdrawn,
}

public enum LinkCloser
{
    Merge,
    Owner,
    Session,
}

/// <summary>What a card waits on: one pull request, or every pull request another card watches.</summary>
/// <param name="Target">The pull request's address, or the blocking card's key.</param>
/// <param name="Title">The blocking card's title when the link was made; null for a pull request.</param>
public sealed record LinkBlocker(BlockerKind Kind, string Target, string? Title)
{
    [JsonIgnore]
    public bool IsCard => Kind == BlockerKind.Card;

    public static LinkBlocker PullRequest(string url) => new(BlockerKind.PullRequest, PullRequestUrl.Normalise(url), null);

    public static LinkBlocker Card(string key, string title) => new(BlockerKind.Card, key, title);

    public bool Same(LinkBlocker other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return Kind == other.Kind
               && (IsCard
                   ? string.Equals(Target, other.Target, StringComparison.OrdinalIgnoreCase)
                   : PullRequestUrl.Same(Target, other.Target));
    }
}

/// <summary>How a link stopped being open.</summary>
/// <param name="PullRequest">For a merge, the pull request whose merge cleared it.</param>
/// <param name="Text">The closure in words, for the drawer and the tools.</param>
public sealed record LinkClosure(LinkCloser By, string? PullRequest, string? Session, string Text);

/// <summary>One "blocked by" link, kept on the blocked card.</summary>
/// <param name="Card">The blocked card.</param>
/// <param name="MadeBySession">The session of the blocked card that made it, or null when the owner made it.</param>
/// <param name="AbandonedTold">The ledger keys of abandoned blocking pull requests the blocked card has been told of.</param>
/// <param name="ClearedMessageId">The mailbox message that told the blocked card the link cleared.</param>
/// <param name="WatchAdded">Making the link is what had the blocked card watch the blocking pull request, so closing it takes the watch away again.</param>
public sealed record BlockLink(
    string Id,
    string Card,
    string CardTitle,
    LinkBlocker Blocker,
    string? MadeBySession,
    DateTimeOffset MadeUtc,
    string? Reason,
    LinkState State,
    DateTimeOffset? ClosedUtc,
    LinkClosure? Closure,
    IReadOnlyList<string> AbandonedTold,
    string? ClearedMessageId,
    bool WatchAdded = false)
{
    [JsonIgnore]
    public bool IsOpen => State == LinkState.Open;

    public static string NewId() => "L" + Guid.NewGuid().ToString("N")[..8];
}

/// <summary>The <c>links</c> section of a blocked card.</summary>
public sealed record LinksCardData(IReadOnlyList<BlockLink> Links)
{
    public static LinksCardData Empty { get; } = new([]);
}
