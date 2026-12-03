using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>
/// <c>owner-events.jsonl</c>: what the owner did on the board, by the card it concerns, one line each,
/// appended; and, beside it, when each card's session last called events(), so it is given only what is new.
/// </summary>
public sealed class OwnerEventLog
{
    private readonly JsonLinesLog<OwnerEvent> _log;
    private readonly JsonDocumentStore<Dictionary<string, DateTimeOffset>> _marks;
    private readonly Lock _gate = new();

    /// <summary>
    /// Creates the log over a file; the read marks go beside it. Marks that cannot be read are written over, as they always
    /// were: the worst they cost is a session told again of what it has seen.
    /// </summary>
    public OwnerEventLog(string filePath)
    {
        _log = new JsonLinesLog<OwnerEvent>(filePath);
        _marks = new JsonDocumentStore<Dictionary<string, DateTimeOffset>>(Path.ChangeExtension(filePath, ".read.json"),
            "the owner event marks", StoreFailureMode.FailClosed);
    }

    /// <summary>Where the events are kept.</summary>
    public string FilePath => _log.FilePath;

    /// <summary>Adds an event.</summary>
    public void Add(OwnerEvent owned)
    {
        ArgumentNullException.ThrowIfNull(owned);
        _log.Append(owned);
    }

    /// <summary>
    /// The card's events since its session last asked, oldest first, and marks them read; on the first call, every event.
    /// </summary>
    public IReadOnlyList<OwnerEvent> TakeNew(string cardKey, DateTimeOffset now)
    {
        lock (_gate)
        {
            Dictionary<string, DateTimeOffset> marks = new(_marks.Load() ?? [], StringComparer.OrdinalIgnoreCase);
            DateTimeOffset since = marks.GetValueOrDefault(cardKey);
            List<OwnerEvent> events = All().Where(owned => string.Equals(owned.CardKey, cardKey, StringComparison.OrdinalIgnoreCase) && owned.AtUtc > since)
                .ToList();
            marks[cardKey] = now;
            _marks.Save(marks);

            return events;
        }
    }

    /// <summary>Every event, oldest first; a line cut off by a crash mid-write is skipped and the rest still read.</summary>
    public IReadOnlyList<OwnerEvent> All() => _log.Read();
}
