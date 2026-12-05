using Theseus.Model.Domain;

namespace Theseus.Model.Persistence;

/// <summary>
/// What was done to cards that is not a run of their own, such as a project's session pausing one: an append-only
/// <c>card-events.jsonl</c>, read for a card's Properties. A line that cannot be written is dropped rather than taking
/// the board down, as the run log does.
/// </summary>
public sealed class CardEventLog
{
    private readonly JsonLinesLog<CardEvent> _log;

    /// <summary>Creates the log over its file.</summary>
    public CardEventLog(string path) => _log = new JsonLinesLog<CardEvent>(path);

    /// <summary>Adds an event.</summary>
    public void Append(CardEvent cardEvent)
    {
        ArgumentNullException.ThrowIfNull(cardEvent);
        _log.Append(cardEvent);
    }

    /// <summary>A card's events, oldest first; a line that does not read is skipped.</summary>
    public IReadOnlyList<CardEvent> For(string cardKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        return [.. All().Where(read => string.Equals(read.CardKey, cardKey, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Each card's latest start or resume given work by another card's session, read once for every card.</summary>
    public IReadOnlyDictionary<string, CardEvent> LatestHandIns()
    {
        Dictionary<string, CardEvent> latest = new Dictionary<string, CardEvent>(StringComparer.OrdinalIgnoreCase);

        foreach (CardEvent? read in All().Where(read => read is { By: not null, Instruction: not null }))
        {
            latest[read.CardKey] = read;
        }

        return latest;
    }

    /// <summary>Every card's events, oldest first; a line that does not read is skipped.</summary>
    public IReadOnlyList<CardEvent> All() => _log.Read();
}
