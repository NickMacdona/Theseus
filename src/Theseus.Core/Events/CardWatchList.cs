using Theseus.Core.Domain;

namespace Theseus.Core.Events;

/// <summary>
/// The board's one watch list: which card watches which pull requests. A registry service, present
/// whether or not a pack is loaded: <c>registry.Service&lt;ICardWatchList&gt;()</c>. Reads answer from
/// memory, so they are safe inside a feed handler.
/// </summary>
public interface ICardWatchList
{
    IReadOnlyList<CardWatch> Cards { get; }

    CardWatch? Find(string cardKey);

    /// <summary>
    /// Rebuilds the list from the board. Call from a refresh participant's gather with the
    /// snapshot's cards: the first caller for a snapshot rebuilds, the others wait for it.
    /// </summary>
    Task RefreshAsync(IReadOnlyList<Workstream> cards, CancellationToken cancellationToken);

    /// <summary>Has the card watch a pull request, as a session's own request does.</summary>
    /// <returns>False when the card had already registered it.</returns>
    Task<bool> WatchAsync(string cardKey, string url, CancellationToken cancellationToken);

    /// <returns>False when the card had not registered it.</returns>
    Task<bool> UnwatchAsync(string cardKey, string url, CancellationToken cancellationToken);
}

public sealed class CardWatchList : ICardWatchList, IDisposable
{
    private readonly CardWatchStore _store;
    private readonly WatchBook _book;
    private readonly WatchListBuilder _builder;
    private readonly SemaphoreSlim _turn = new(1, 1);
    private IReadOnlyList<Workstream>? _built;

    public CardWatchList(CardWatchStore store, WatchBook book, WatchListBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(builder);

        _store = store;
        _book = book;
        _builder = builder;
    }

    public IReadOnlyList<CardWatch> Cards => _book.Cards;

    public CardWatch? Find(string cardKey) => _book.Find(cardKey);

    public async Task RefreshAsync(IReadOnlyList<Workstream> cards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (ReferenceEquals(_built, cards))
            {
                return;
            }

            _book.Replace(await _builder.BuildAsync(cards, cancellationToken).ConfigureAwait(false));
            _built = cards;
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<bool> WatchAsync(string cardKey, string url, CancellationToken cancellationToken)
    {
        bool added = await _store.WatchAsync(cardKey, url, cancellationToken).ConfigureAwait(false);

        _book.Registered(cardKey);

        return added;
    }

    public async Task<bool> UnwatchAsync(string cardKey, string url, CancellationToken cancellationToken)
    {
        bool removed = await _store.UnwatchAsync(cardKey, url, cancellationToken).ConfigureAwait(false);

        _book.Registered(cardKey);

        return removed;
    }

    public void Dispose() => _turn.Dispose();
}
