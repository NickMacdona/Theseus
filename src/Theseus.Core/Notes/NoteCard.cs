using Theseus.Core.Domain;
using Theseus.Core.Sessions;

namespace Theseus.Core.Notes;

public enum CardSessionState
{
    None,
    Working,
    Idle,
    Waiting,
}

/// <summary>A card as the notes tools describe it: who it is, where it sits, and what its session is doing.</summary>
/// <param name="Stage">The lane the card sits in.</param>
/// <param name="SessionId">The card's live session, or null when none is running.</param>
public sealed record NoteCard(
    string Key,
    string Title,
    string Stage,
    string? Area,
    bool IsArchived,
    string? SessionId,
    CardSessionState Session)
{
    public static NoteCard From(Workstream card, IReadOnlyList<LiveSession> live)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(live);

        LiveSession? session = card.LastSessionId is { } sessionId
            ? live.FirstOrDefault(running => string.Equals(running.SessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            : null;

        return new NoteCard(card.Key, card.Title, card.Column, card.Area, card.IsArchived, session?.SessionId,
            session is null ? CardSessionState.None : StateOf(session.Status));
    }

    /// <summary>What the session registry's status word means for a card. A live session with a word not known here is working.</summary>
    public static CardSessionState StateOf(string? status) => status?.ToLowerInvariant() switch
    {
        "idle" => CardSessionState.Idle,
        "waiting" => CardSessionState.Waiting,
        _ => CardSessionState.Working,
    };

    public static string Describe(CardSessionState state) => state switch
    {
        CardSessionState.Working => "working",
        CardSessionState.Idle => "idle",
        CardSessionState.Waiting => "waiting on the owner",
        _ => "none",
    };
}
