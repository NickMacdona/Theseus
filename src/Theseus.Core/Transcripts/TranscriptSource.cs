namespace Theseus.Core.Transcripts;

/// <summary>
/// One transcript file. <see cref="SessionId"/> is always the board's session; a sub-agent's file
/// carries its parent's session id and its own <see cref="AgentId"/>, which is null for the session's
/// main transcript.
/// </summary>
public sealed record TranscriptSource(string SessionId, string? AgentId, string Path)
{
    public bool IsSubAgent => AgentId is not null;
}
