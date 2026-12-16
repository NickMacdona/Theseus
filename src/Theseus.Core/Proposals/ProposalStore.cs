using Theseus.Core.Cards;

namespace Theseus.Core.Proposals;

/// <summary>
/// The single place proposals are read and changed: one section per card in the card data store, so
/// a card's proposals go when the card is deleted. Every change goes through
/// <see cref="UpdateAsync"/>, which serialises them.
/// </summary>
public sealed class ProposalStore
{
    private readonly ICardDataStore _data;
    private readonly CardPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ProposalStore(ICardDataStore data, string cardsRoot)
    {
        ArgumentNullException.ThrowIfNull(data);

        _data = data;
        _paths = new CardPaths(cardsRoot);
    }

    /// <exception cref="CardDataException">The card's section was written by another schema version.</exception>
    public async Task<CardProposals> ReadAsync(string cardKey, CancellationToken cancellationToken)
    {
        CardProposals? read = await _data.ReadAsync<CardProposals>(cardKey, CardProposals.Section, cancellationToken).ConfigureAwait(false);

        if (read is null)
        {
            return CardProposals.None;
        }

        if (read.SchemaVersion != CardProposals.CurrentSchemaVersion)
        {
            string path = _paths.SectionFile(cardKey, CardProposals.Section);

            throw new CardDataException(path,
                $"The proposals file {path} has schema version {read.SchemaVersion}; this build reads version {CardProposals.CurrentSchemaVersion}.");
        }

        return read;
    }

    /// <summary>Every card that has a proposals section, cards no longer on the board included.</summary>
    public async Task<IReadOnlyDictionary<string, CardProposals>> ReadAllAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, CardProposals> all = new(StringComparer.OrdinalIgnoreCase);

        foreach (string key in await _data.CardsWithAsync(CardProposals.Section, cancellationToken).ConfigureAwait(false))
        {
            all[key] = await ReadAsync(key, cancellationToken).ConfigureAwait(false);
        }

        return all;
    }

    /// <summary>Every proposal waiting for the owner, on every card, oldest first.</summary>
    public async Task<IReadOnlyList<Proposal>> WaitingAsync(CancellationToken cancellationToken) =>
        [.. (await ReadAllAsync(cancellationToken).ConfigureAwait(false)).Values
            .SelectMany(card => card.Proposals)
            .Where(proposal => proposal.IsWaiting)
            .OrderBy(proposal => proposal.CreatedUtc)
            .ThenBy(proposal => proposal.Id, StringComparer.Ordinal)];

    /// <summary>Applies a change to one card and returns what was written. A change that returns its input writes nothing.</summary>
    public async Task<CardProposals> UpdateAsync(string cardKey, Func<CardProposals, CardProposals> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            CardProposals current = await ReadAsync(cardKey, cancellationToken).ConfigureAwait(false);
            CardProposals changed = change(current);

            if (!ReferenceEquals(changed, current))
            {
                await _data.WriteAsync(cardKey, CardProposals.Section, changed, cancellationToken).ConfigureAwait(false);
            }

            return changed;
        }
        finally
        {
            _gate.Release();
        }
    }
}
