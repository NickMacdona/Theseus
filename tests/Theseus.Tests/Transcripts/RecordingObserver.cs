using Theseus.Core.Transcripts;

namespace Theseus.Tests.Transcripts;

internal sealed class RecordingObserver : ITranscriptObserver
{
    public List<(TranscriptSource Source, IReadOnlyList<TranscriptLine> Lines)> Batches { get; } = [];

    public List<(TranscriptSource Source, SubAgentMeta Meta)> Metas { get; } = [];

    public List<(TranscriptSource Source, TranscriptRestartReason Reason)> Restarts { get; } = [];

    public List<(TranscriptSource Source, long Offset)> MalformedLines { get; } = [];

    public int Calls => Batches.Count + Metas.Count + Restarts.Count + MalformedLines.Count;

    public IEnumerable<TranscriptLine> Lines => Batches.SelectMany(batch => batch.Lines);

    public IEnumerable<string?> Uuids => Lines.Select(line => line.Uuid);

    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines) => Batches.Add((source, lines));

    public void OnSubAgentMeta(TranscriptSource source, SubAgentMeta meta) => Metas.Add((source, meta));

    public void OnRestarted(TranscriptSource source, TranscriptRestartReason reason) => Restarts.Add((source, reason));

    public void OnMalformedLine(TranscriptSource source, long byteOffset) => MalformedLines.Add((source, byteOffset));

    public void Clear()
    {
        Batches.Clear();
        Metas.Clear();
        Restarts.Clear();
        MalformedLines.Clear();
    }
}

internal sealed class ThrowingObserver : ITranscriptObserver
{
    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines) =>
        throw new InvalidOperationException("observer failure for the test");
}
