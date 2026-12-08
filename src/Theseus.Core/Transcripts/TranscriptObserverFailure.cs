namespace Theseus.Core.Transcripts;

public sealed record TranscriptObserverFailure(ITranscriptObserver Observer, TranscriptSource Source, Exception Exception);
