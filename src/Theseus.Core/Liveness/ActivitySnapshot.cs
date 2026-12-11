namespace Theseus.Core.Liveness;

public sealed record ToolActivity(string Name, DateTimeOffset StartedUtc);

/// <summary>
/// The latest facts about one transcript. <see cref="WatchedSinceUtc"/> is when the board first
/// heard of it, the reference used until it writes a line. <see cref="NotifiedQuietSinceUtc"/> is
/// the reference of the quiet spell the owner has already been told about.
/// </summary>
public sealed record ActivityFacts(
    DateTimeOffset WatchedSinceUtc,
    DateTimeOffset? LastLineUtc,
    ToolActivity? LastTool,
    ToolActivity? OpenTool,
    DateTimeOffset? NotifiedQuietSinceUtc)
{
    public DateTimeOffset ReferenceUtc => LastLineUtc ?? WatchedSinceUtc;
}

public sealed record SubAgentActivity(
    string AgentId,
    string? AgentType,
    string? Description,
    bool Finished,
    DateTimeOffset? FinishedUtc,
    ActivityFacts Facts);

public sealed record SessionActivitySnapshot(string SessionId, ActivityFacts Facts, IReadOnlyList<SubAgentActivity> SubAgents)
{
    /// <summary>The latest line in the session's own transcript or in that of any of its sub-agents still running.</summary>
    /// <remarks>
    /// A probably dead sub-agent is left in: its last line is older than the gone threshold, so it cannot keep the
    /// session alive, and leaving it in keeps the reference of the spell the owner was told about.
    /// </remarks>
    public DateTimeOffset ReferenceUtc =>
        SubAgents.Where(agent => !agent.Finished).Select(agent => agent.Facts.LastLineUtc).Append(Facts.LastLineUtc).Max()
        ?? Facts.WatchedSinceUtc;

    /// <summary>A sub-agent still running wrote after the session's own last line.</summary>
    public bool KeptBySubAgents => ReferenceUtc > Facts.ReferenceUtc;
}
