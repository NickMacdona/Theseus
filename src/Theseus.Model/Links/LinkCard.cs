using Theseus.Model.Domain;

namespace Theseus.Model.Links;

/// <summary>What link status needs to know about one card on the board.</summary>
/// <param name="Key">The workstream's key.</param>
/// <param name="Title">Its title, for sentences.</param>
/// <param name="IsArchived">Whether it is retired.</param>
/// <param name="IsBlocked">Whether the owner marked it blocked.</param>
/// <param name="IsLive">Whether a session is open for it now.</param>
/// <param name="LastRunStartedUtc">When its newest run started, if it has ever run.</param>
/// <param name="IsDone">Whether it sits in the board's last stage.</param>
/// <param name="LastRunCrashed">Whether its newest run ended unexpectedly rather than closing cleanly.</param>
public sealed record LinkCard(
    string Key,
    string Title,
    bool IsArchived,
    bool IsBlocked,
    bool IsLive,
    DateTimeOffset? LastRunStartedUtc,
    bool IsDone = false,
    bool LastRunCrashed = false)
{
    /// <summary>What link status needs to know about one card of a board snapshot.</summary>
    public static LinkCard Of(BoardSnapshotCard card) =>
        new(card.Key, card.Title, card.Workstream.IsArchived, card.Workstream.IsBlocked || card.Workstream.IsPaused, card.IsLive,
            card.LastRunStartedUtc, card.IsDone, card.LastRunCrashed);
}
