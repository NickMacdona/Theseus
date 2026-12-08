namespace Theseus.Core.Transcripts;

/// <summary>The compactMetadata of a compact_boundary line.</summary>
public sealed record CompactionMetadata(string? Trigger, long? PreTokens, long? PostTokens);
