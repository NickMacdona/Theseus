using System.Collections.Concurrent;
using Theseus.Core.Domain;

namespace Theseus.Core.Lineage;

/// <summary>
/// What the feature knows in memory, for the callers that cannot wait on a file: the launch
/// contributor, the transcript observer and the views. The store is the truth; this is kept in step
/// with it by whoever writes.
/// </summary>
public sealed class LineageBook
{
    private readonly ConcurrentDictionary<string, CardLineage> _lineages = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SessionGauge> _gauges = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _openings = new(StringComparer.OrdinalIgnoreCase);
    private volatile IReadOnlyList<Workstream> _cards = [];

    /// <summary>The cards on the board as of the last refresh.</summary>
    public IReadOnlyList<Workstream> Cards => _cards;

    public void SetCards(IReadOnlyList<Workstream> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);

        _cards = cards;
    }

    public Workstream? Card(string cardKey) =>
        _cards.FirstOrDefault(card => string.Equals(card.Key, cardKey, StringComparison.OrdinalIgnoreCase));

    public string? CardForSession(string sessionId) =>
        _cards.FirstOrDefault(card => string.Equals(card.LastSessionId, sessionId, StringComparison.OrdinalIgnoreCase))?.Key;

    public CardLineage Lineage(string cardKey) =>
        _lineages.TryGetValue(cardKey, out CardLineage? lineage) ? lineage : CardLineage.None;

    public IReadOnlyDictionary<string, CardLineage> Lineages => new Dictionary<string, CardLineage>(_lineages, StringComparer.OrdinalIgnoreCase);

    public void Put(string cardKey, CardLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);

        _lineages[cardKey] = lineage;

        if (lineage.Gauge is { } gauge)
        {
            _gauges.AddOrUpdate(gauge.SessionId, gauge, (_, known) => known.LastOffset >= gauge.LastOffset ? known : gauge);
        }
    }

    /// <summary>
    /// Replaces what is known with what the store holds now, dropping cards whose files have gone. A
    /// card about to be launched as a fork is kept: the read this came from may predate its file.
    /// </summary>
    public void PutAll(IReadOnlyDictionary<string, CardLineage> lineages)
    {
        ArgumentNullException.ThrowIfNull(lineages);

        foreach (string gone in _lineages.Keys.Where(key => !lineages.ContainsKey(key) && !_openings.ContainsKey(key)).ToList())
        {
            _lineages.TryRemove(gone, out _);
        }

        foreach (KeyValuePair<string, CardLineage> entry in lineages)
        {
            Put(entry.Key, entry.Value);
        }
    }

    public SessionGauge? Gauge(string? sessionId) =>
        sessionId is not null && _gauges.TryGetValue(sessionId, out SessionGauge? gauge) ? gauge : null;

    public void SetGauge(SessionGauge gauge)
    {
        ArgumentNullException.ThrowIfNull(gauge);

        _gauges[gauge.SessionId] = gauge;
    }

    public void ForgetGauge(string sessionId) => _gauges.TryRemove(sessionId, out _);

    /// <summary>What the next fork launch of this card is to open with.</summary>
    public void ExpectFork(string cardKey, string opening) => _openings[cardKey] = opening;

    public string? ExpectedOpening(string cardKey) =>
        _openings.TryGetValue(cardKey, out string? opening) ? opening : null;

    public void ForkLaunched(string cardKey) => _openings.TryRemove(cardKey, out _);
}
