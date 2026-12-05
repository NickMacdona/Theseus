using Theseus.Model.Persistence;

namespace Theseus.Model.Attention;

/// <summary>
/// <c>attention.jsonl</c>: one closed interval per line, appended and never rewritten. Only closed
/// intervals are written, so the file holds a line per change of tab or session state rather than
/// a line per sample, and a line this build cannot read is skipped rather than failing the file.
/// </summary>
public sealed class AttentionLog
{
    private readonly JsonLinesLog<AttentionInterval> _log;

    /// <summary>Creates a log over a file.</summary>
    public AttentionLog(string filePath) => _log = new JsonLinesLog<AttentionInterval>(filePath);

    /// <summary>Where the log is.</summary>
    public string FilePath => _log.FilePath;

    /// <summary>Adds intervals to the end of the file.</summary>
    public void Append(IReadOnlyList<AttentionInterval> intervals)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        _log.Append(intervals);
    }

    /// <summary>Every interval in the file that can be read.</summary>
    public IReadOnlyList<AttentionInterval> Read() => _log.Read();
}
