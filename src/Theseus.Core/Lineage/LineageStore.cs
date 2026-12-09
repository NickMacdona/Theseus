using Theseus.Core.Cards;
using Theseus.Core.Persistence;

namespace Theseus.Core.Lineage;

/// <summary>
/// The single place lineage is read and changed. Every change goes through
/// <see cref="UpdateAsync"/>, which serialises them: the transcript observer and the owner's actions
/// both rewrite a card's whole section, and an unserialised pair would lose one of the two.
/// </summary>
public sealed class LineageStore
{
    private const string SummaryFolder = "lineage";

    private readonly ICardDataStore _data;
    private readonly CardPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public LineageStore(ICardDataStore data, string cardsRoot)
    {
        ArgumentNullException.ThrowIfNull(data);

        _data = data;
        _paths = new CardPaths(cardsRoot);
    }

    public async Task<CardLineage> ReadAsync(string cardKey, CancellationToken cancellationToken) =>
        await _data.ReadAsync<CardLineage>(cardKey, CardLineage.Section, cancellationToken).ConfigureAwait(false)
        ?? CardLineage.None;

    /// <summary>Every card that has lineage, cards no longer on the board included.</summary>
    public async Task<IReadOnlyDictionary<string, CardLineage>> ReadAllAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, CardLineage> all = new(StringComparer.OrdinalIgnoreCase);

        foreach (string key in await _data.CardsWithAsync(CardLineage.Section, cancellationToken).ConfigureAwait(false))
        {
            all[key] = await ReadAsync(key, cancellationToken).ConfigureAwait(false);
        }

        return all;
    }

    /// <summary>Applies a change to one card and returns what was written. An unchanged value is not written.</summary>
    public async Task<CardLineage> UpdateAsync(string cardKey, Func<CardLineage, CardLineage> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            CardLineage current = await ReadAsync(cardKey, cancellationToken).ConfigureAwait(false);
            CardLineage changed = change(current);

            if (!ReferenceEquals(changed, current) && !Same(changed, current))
            {
                await _data.WriteAsync(cardKey, CardLineage.Section, changed, cancellationToken).ConfigureAwait(false);
            }

            return changed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public string SummaryPathFor(string cardKey, string checkpointId) =>
        Path.Combine(_paths.FolderFor(cardKey), SummaryFolder, CardPaths.Checked(checkpointId, "checkpoint id") + "-summary.md");

    public async Task<string> SaveSummaryAsync(string cardKey, string checkpointId, string text, CancellationToken cancellationToken)
    {
        string path = SummaryPathFor(cardKey, checkpointId);

        await Task.Run(() => AtomicFile.WriteAllText(path, text), cancellationToken).ConfigureAwait(false);

        return path;
    }

    private static bool Same(CardLineage left, CardLineage right) =>
        left.Title == right.Title
        && left.Origin == right.Origin
        && left.Gauge == right.Gauge
        && left.Checkpoints.SequenceEqual(right.Checkpoints)
        && left.Children.SequenceEqual(right.Children);
}
