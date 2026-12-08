namespace Theseus.Core.Transcripts;

/// <summary>
/// Follows the transcripts of the sessions on the board, and those of their sub-agents, reading
/// only what was appended since the last pass. Offsets survive a restart.
/// </summary>
public interface ITranscriptFollower
{
    void Follow(string sessionId);

    void Unfollow(string sessionId);

    void Subscribe(ITranscriptObserver observer);

    /// <summary>
    /// One pass over every followed session: new complete lines, new sub-agent files and changed
    /// meta files go to every subscriber, then the offsets are saved. A trailing line without its
    /// newline is held back until it is complete. Passes never overlap; a second call waits.
    /// </summary>
    /// <exception cref="TranscriptObserverException">An observer threw; thrown after the pass completed.</exception>
    /// <exception cref="InvalidDataException">The offsets file exists but cannot be read.</exception>
    Task<TranscriptPass> PumpAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Streams the session and its sub-agents from their first line to <paramref name="observer"/>
    /// only, leaving the stored offsets as they were. <paramref name="progress"/> receives the bytes
    /// consumed so far. A session with no transcript yet delivers nothing.
    /// </summary>
    Task ReplayAsync(string sessionId, ITranscriptObserver observer, IProgress<long>? progress, CancellationToken cancellationToken);
}
