namespace Theseus.Core.Lineage;

public enum CheckpointKind
{
    /// <summary>Recorded by the board when it saw the session's conversation compacted.</summary>
    Compaction,

    /// <summary>Recorded by the owner from the card, without compacting.</summary>
    Owner,
}

/// <summary>
/// A recorded moment in a card's session. It is a record of where the session was, not a place a
/// later fork can go back to: a fork always takes its parent as it is when the fork is made.
/// </summary>
/// <param name="LineUuid">The latest transcript line seen at that moment; for a compaction, its boundary line.</param>
/// <param name="Turns">How many prompts the session had taken, counted from the lines the follower delivered.</param>
/// <param name="ContextTokens">The context size if the transcript gave one.</param>
public sealed record Checkpoint(
    string Id,
    string Name,
    CheckpointKind Kind,
    DateTimeOffset AtUtc,
    string SessionId,
    string? LineUuid,
    long? ByteOffset,
    int Turns,
    long? ContextTokens)
{
    public string? Trigger { get; init; }

    public long? PreTokens { get; init; }

    public long? PostTokens { get; init; }

    /// <summary>The file the compaction's summary text was saved to, once its line has been read.</summary>
    public string? SummaryPath { get; init; }
}

public enum ForkState
{
    /// <summary>The card exists and its launch has not been confirmed or refused yet.</summary>
    Pending,

    /// <summary>The session start receipt named the session id the board chose.</summary>
    Started,

    /// <summary>The session started under an id other than the one the board chose.</summary>
    Mismatch,

    /// <summary>The tab was started and no session start was seen in the time allowed.</summary>
    Unconfirmed,

    Failed,
}

/// <summary>Where a card came from, written once when the split made it.</summary>
/// <param name="ParentTurnsAtFork">The parent's turn count when the fork was made.</param>
/// <param name="ParentTurnsSinceCheckpoint">How many turns the parent had taken after that checkpoint; null with no checkpoint.</param>
/// <param name="Role">The owner's role line, as typed.</param>
/// <param name="RoleName">The short name set in the session's environment.</param>
public sealed record ForkOrigin(
    string ParentKey,
    string ParentTitle,
    string ParentSessionId,
    string? CheckpointId,
    string? CheckpointName,
    DateTimeOffset ForkedUtc,
    int ParentTurnsAtFork,
    int? ParentTurnsSinceCheckpoint,
    string Role,
    string RoleName)
{
    /// <summary>The session id the board chose for the fork before starting it.</summary>
    public string? MintedSessionId { get; init; }

    public string? LaunchId { get; init; }

    /// <summary>The session id the session start receipt reported.</summary>
    public string? SeenSessionId { get; init; }

    public ForkState State { get; init; } = ForkState.Pending;

    /// <summary>Why the fork failed, or what did not match.</summary>
    public string? Detail { get; init; }

    /// <summary>The parent's checkpoints this card has already been told about.</summary>
    public IReadOnlyList<string> ToldCheckpointIds { get; init; } = [];
}

public sealed record ForkChild(string Key, string Title, DateTimeOffset ForkedUtc);

/// <summary>
/// What the follower has shown of one session so far. <see cref="LastOffset"/> is what makes a line
/// delivered twice count once.
/// </summary>
public sealed record SessionGauge(string SessionId, int Turns, long? ContextTokens, string? LastLineUuid, long LastOffset)
{
    public static SessionGauge Empty(string sessionId) => new(sessionId, 0, null, null, -1);
}

/// <summary>Everything this feature keeps for one card.</summary>
public sealed record CardLineage
{
    public const string Section = "lineage";

    public static CardLineage None { get; } = new();

    /// <summary>The card's title when it was last on the board, so a card that has gone can still be named.</summary>
    public string? Title { get; init; }

    public IReadOnlyList<Checkpoint> Checkpoints { get; init; } = [];

    public ForkOrigin? Origin { get; init; }

    public IReadOnlyList<ForkChild> Children { get; init; } = [];

    public SessionGauge? Gauge { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Checkpoint? LatestCheckpoint => Checkpoints.Count == 0 ? null : Checkpoints.MaxBy(checkpoint => checkpoint.AtUtc);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => Checkpoints.Count == 0 && Origin is null && Children.Count == 0 && Gauge is null;
}
