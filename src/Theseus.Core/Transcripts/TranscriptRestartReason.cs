namespace Theseus.Core.Transcripts;

public enum TranscriptRestartReason
{
    /// <summary>The file is now shorter than the offset already read.</summary>
    Truncated,

    /// <summary>The bytes already read are no longer at the start of the file.</summary>
    Replaced,
}
