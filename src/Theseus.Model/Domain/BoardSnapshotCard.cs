using Theseus.Model.Links;

namespace Theseus.Model.Domain;

/// <summary>One card as the board last saw it, for readers off the UI thread.</summary>
/// <param name="Workstream">The card's workstream, as loaded.</param>
/// <param name="Handoff">Its handoff, resolved when the snapshot was taken: the stored path, or the one found or proposed.</param>
/// <param name="Lifecycle">What the card showed.</param>
/// <param name="IsLive">Whether a session was open for it.</param>
/// <param name="IsDone">Whether it sat in the board's last stage.</param>
/// <param name="LastRunStartedUtc">When its newest run started, if it has run.</param>
/// <param name="LastRunCrashed">Whether that run ended unexpectedly.</param>
public sealed record BoardSnapshotCard(
    Workstream Workstream,
    string Handoff,
    SessionLifecycle Lifecycle,
    bool IsLive,
    bool IsDone,
    DateTimeOffset? LastRunStartedUtc,
    bool LastRunCrashed)
{
    /// <summary>The card's key.</summary>
    public string Key => Workstream.Key;

    /// <summary>Why it is stopped, as its card says (1.1e AC 12), for workstreams(); null when its own line says enough.</summary>
    public string? StopLine { get; init; }

    /// <summary>
    /// The project a scenario writer works for, found by the project home it reads: a writer is not a member card. A
    /// verifier needs none, being a member through the card it checks. Null for every other card.
    /// </summary>
    public string? ProjectOfRole { get; init; }

    /// <summary>The card's title.</summary>
    public string Title => Workstream.Title;

    /// <summary>What link status needs to know about it.</summary>
    public LinkCard ToLinkCard() =>
        new(Key, Title, Workstream.IsArchived, Workstream.IsBlocked || Workstream.IsPaused, IsLive, LastRunStartedUtc, IsDone, LastRunCrashed);
}
