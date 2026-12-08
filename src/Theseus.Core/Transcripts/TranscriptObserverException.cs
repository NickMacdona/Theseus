namespace Theseus.Core.Transcripts;

/// <summary>
/// Thrown by <see cref="ITranscriptFollower.PumpAsync"/> after a completed pass in which one or more
/// observers threw. The pass itself finished and its offsets were saved; <see cref="Pass"/> says what
/// it did.
/// </summary>
public sealed class TranscriptObserverException : AggregateException
{
    public TranscriptObserverException(TranscriptPass pass, IReadOnlyList<TranscriptObserverFailure> failures)
        : base(
            $"{failures.Count} transcript observer call(s) threw during the pass; the pass completed for every other observer and file.",
            failures.Select(failure => failure.Exception))
    {
        Pass = pass;
        Failures = failures;
    }

    public TranscriptPass Pass { get; }

    public IReadOnlyList<TranscriptObserverFailure> Failures { get; }
}
