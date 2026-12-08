namespace Theseus.Core.Transcripts;

/// <summary>
/// Receives transcript lines in file order, in batches. Calls arrive on a thread-pool thread, one
/// at a time per follower. Delivery is at least once: lines delivered just before a crash, before
/// the offsets were saved, are delivered again on the next run, so an observer keys anything it
/// counts on <see cref="TranscriptLine.Uuid"/> or the line's offset.
/// </summary>
public interface ITranscriptObserver
{
    void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines);

    /// <summary>Sent after the agent's lines read in the same pass, whenever its meta file changed.</summary>
    void OnSubAgentMeta(TranscriptSource source, SubAgentMeta meta)
    {
    }

    /// <summary>The file is about to be delivered again from its first line.</summary>
    void OnRestarted(TranscriptSource source, TranscriptRestartReason reason)
    {
    }

    /// <summary>A line that is not a JSON object. It is skipped and never delivered as a line.</summary>
    void OnMalformedLine(TranscriptSource source, long byteOffset)
    {
    }
}
