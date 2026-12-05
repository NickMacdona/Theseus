using Theseus.Model.Persistence;

namespace Theseus.Model.Attention;

/// <summary>
/// <c>work.jsonl</c>: every start and stop a session reports, one per line, appended and never
/// rewritten. Written from the session time server, which serves several sessions at once, so every
/// append is serialised; a line this build cannot read is skipped rather than failing the file.
/// </summary>
public sealed class WorkLog
{
    private readonly JsonLinesLog<WorkMark> _log;

    /// <summary>Creates a log over a file.</summary>
    public WorkLog(string filePath) => _log = new JsonLinesLog<WorkMark>(filePath);

    /// <summary>Where the log is.</summary>
    public string FilePath => _log.FilePath;

    /// <summary>Adds a mark to the end of the file.</summary>
    public void Append(WorkMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        _log.Append(mark);
    }

    /// <summary>Every mark in the file that can be read, in the order written.</summary>
    public IReadOnlyList<WorkMark> Read() => _log.Read();
}
