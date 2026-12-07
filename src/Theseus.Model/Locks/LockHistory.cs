using Theseus.Model.Persistence;

namespace Theseus.Model.Locks;

/// <summary>
/// <c>locks-history.jsonl</c>: every grant, release, drop and change the owner makes, appended and never
/// rewritten, so what contention costs can be measured rather than guessed. Only Theseus writes it.
/// </summary>
public sealed class LockHistory
{
    private readonly JsonLinesLog<LockEvent> _log;

    /// <summary>Creates a history over a file.</summary>
    public LockHistory(string filePath) => _log = new JsonLinesLog<LockEvent>(filePath);

    /// <summary>Where the history is.</summary>
    public string FilePath => _log.FilePath;

    /// <summary>Adds an event to the end of the file.</summary>
    public void Append(LockEvent lockEvent)
    {
        ArgumentNullException.ThrowIfNull(lockEvent);
        _log.Append(lockEvent);
    }

    /// <summary>Every event in the file that can be read, in the order written.</summary>
    public IReadOnlyList<LockEvent> Read() => _log.Read();
}
