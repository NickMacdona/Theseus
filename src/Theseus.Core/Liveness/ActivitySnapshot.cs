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
    /// <summary>The latest line in the session's own transcript or any of its sub-agents'.</summary>
    public DateTimeOffset ReferenceUtc =>
        SubAgents.Select(agent => agent.Facts.LastLineUtc).Append(Facts.LastLineUtc).Max() ?? Facts.WatchedSinceUtc;
}
