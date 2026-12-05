using Theseus.Contracts;

namespace Theseus.Model.Stopping;

/// <summary>
/// A stop request waiting to be delivered to one session.
/// </summary>
/// <param name="SessionId">The session it is for.</param>
/// <param name="WorkstreamKey">The workstream that asked, for the board's own reporting.</param>
/// <param name="WorkstreamTitle">What to call that workstream when telling the user what happened.</param>
/// <param name="Text">What the session is asked to do, with its handoff path already filled in.</param>
/// <param name="RequestedUtc">When the request was made.</param>
/// <param name="ExpiresUtc">
/// When it stops being worth delivering. An undelivered request would otherwise wait indefinitely
/// and arrive on the session's next turn - which for a session resumed the following morning means
/// interrupting different work with an instruction about yesterday's.
/// </param>
public sealed record PendingStopRequest(
    string SessionId,
    string WorkstreamKey,
    string WorkstreamTitle,
    string Text,
    DateTimeOffset RequestedUtc,
    DateTimeOffset ExpiresUtc)
{
    /// <summary>The exchange format it was written in.</summary>
    public int FormatVersion { get; init; } = ExchangeFormat.Current;

    /// <summary>
    /// The handover document the session was told to write, kept as a field rather than left inside
    /// the request text. Whether the session did as it was asked is decided by looking at that file,
    /// and reading a path back out of a sentence is not a way to decide anything.
    /// </summary>
    public string? HandoffPath { get; init; }

    /// <summary>
    /// When the stop hook handed the request to its session, which is when the session's turn ended. Null on a
    /// request claimed by a hook older than this field, or whose time could not be written (stop-timing,
    /// 2026-11-18).
    /// </summary>
    public DateTimeOffset? DeliveredUtc { get; init; }
}
