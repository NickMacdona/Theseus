namespace Theseus.Core.Transcripts;

/// <summary>What one <see cref="ITranscriptFollower.PumpAsync"/> pass did.</summary>
public sealed record TranscriptPass(
    int FilesRead,
    long BytesRead,
    int LinesDelivered,
    int MalformedLines,
    int Restarts,
    int MetasDelivered);
