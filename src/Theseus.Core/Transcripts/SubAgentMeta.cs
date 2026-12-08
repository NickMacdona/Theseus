namespace Theseus.Core.Transcripts;

/// <summary>
/// The agent-&lt;id&gt;.meta.json beside a sub-agent transcript. <see cref="Finished"/> is false
/// while the key is absent or null.
/// </summary>
public sealed record SubAgentMeta(string AgentId, string? AgentType, string? Description, string? ToolUseId, bool Finished);
