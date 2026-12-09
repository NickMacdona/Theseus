using System.Collections.Concurrent;
using Theseus.Core.Cards;

namespace Theseus.Core.Review;

/// <summary>
/// The single place board threads are kept: one <see cref="Section"/> section per card, so deleting
/// a card deletes its threads. The board and the sessions' tools both change threads, at any time
/// and from any thread; every change to a card is read, made and written under that card's turn, so
/// none is lost. One instance per process: what it has read it answers from memory.
/// </summary>
public sealed class BoardThreadStore
{
    public const string Section = "board-review";

    private readonly ICardDataStore _data;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _turns = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, BoardThreadFile> _files = new(StringComparer.OrdinalIgnoreCase);

    public BoardThreadStore(ICardDataStore data)
    {
        ArgumentNullException.ThrowIfNull(data);

        _data = data;
    }

    /// <summary>What a card holds as far as this process has read it; null when it has not been read yet.</summary>
    public BoardThreadFile? Held(string cardKey) => _files.GetValueOrDefault(cardKey);

    public Task<IReadOnlyList<string>> CardsAsync(CancellationToken cancellationToken) => _data.CardsWithAsync(Section, cancellationToken);

    /// <exception cref="CardDataException">The card's file cannot be read.</exception>
    public async Task<BoardThreadFile> ReadAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_files.TryGetValue(cardKey, out BoardThreadFile? held))
        {
            return held;
        }

        SemaphoreSlim turn = TurnOf(cardKey);

        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>Reads the card's threads, applies the change and writes the result, as one step.</summary>
    /// <param name="change">Returns what to store and what to hand back. Throwing stores nothing.</param>
    public async Task<T> UpdateAsync<T>(string cardKey, Func<BoardThreadFile, (BoardThreadFile File, T Result)> change, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);
        ArgumentNullException.ThrowIfNull(change);

        SemaphoreSlim turn = TurnOf(cardKey);

        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            BoardThreadFile before = await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);
            (BoardThreadFile after, T result) = change(before);

            if (!ReferenceEquals(before, after))
            {
                await _data.WriteAsync(cardKey, Section, after, cancellationToken).ConfigureAwait(false);
                _files[cardKey] = after;
            }

            return result;
        }
        finally
        {
            turn.Release();
        }
    }

    private SemaphoreSlim TurnOf(string cardKey) => _turns.GetOrAdd(cardKey, _ => new SemaphoreSlim(1, 1));

    private async Task<BoardThreadFile> LoadAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_files.TryGetValue(cardKey, out BoardThreadFile? held))
        {
            return held;
        }

        BoardThreadFile read = await _data.ReadAsync<BoardThreadFile>(cardKey, Section, cancellationToken).ConfigureAwait(false)
                               ?? BoardThreadFile.Empty;

        _files[cardKey] = read;

        return read;
    }
}
