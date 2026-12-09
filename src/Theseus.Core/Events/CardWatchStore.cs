using System.Collections.Concurrent;
using Theseus.Core.Cards;

namespace Theseus.Core.Events;

/// <param name="Watched">Pull request addresses a session of the card asked to have watched.</param>
/// <param name="Sent">The <see cref="PullRequestFact.DedupeKey"/> of each fact already sent to the card, oldest first.</param>
public sealed record EventsCardData(IReadOnlyList<string> Watched, IReadOnlyList<string> Sent)
{
    public static EventsCardData Empty { get; } = new([], []);
}

/// <summary>
/// What this feature keeps per card, in the card's <c>events</c> section. Each card's data is read
/// once and then held, because this is the section's only writer.
/// </summary>
public sealed class CardWatchStore
{
    public const string Section = "events";

    /// <summary>Enough to cover every fact about every pull request of a long piece of work.</summary>
    public const int MaxSentKeys = 500;

    private readonly ICardDataStore _data;
    private readonly ConcurrentDictionary<string, EventsCardData> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _turn = new(1, 1);

    public CardWatchStore(ICardDataStore data)
    {
        ArgumentNullException.ThrowIfNull(data);

        _data = data;
    }

    /// <summary>The addresses registered for a card whose data has been read; empty until then.</summary>
    public IReadOnlyList<string> Watched(string cardKey) =>
        _cards.TryGetValue(cardKey, out EventsCardData? held) ? held.Watched : [];

    public async Task<EventsCardData> GetAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_cards.TryGetValue(cardKey, out EventsCardData? held))
        {
            return held;
        }

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <returns>False when the card already watched it.</returns>
    public Task<bool> WatchAsync(string cardKey, string url, CancellationToken cancellationToken) =>
        ChangeAsync(cardKey, cancellationToken, held =>
            held.Watched.Any(known => PullRequestUrl.Same(known, url))
                ? null
                : held with { Watched = [.. held.Watched, PullRequestUrl.Normalise(url)] });

    /// <returns>False when the card had not registered it.</returns>
    public Task<bool> UnwatchAsync(string cardKey, string url, CancellationToken cancellationToken) =>
        ChangeAsync(cardKey, cancellationToken, held =>
            held.Watched.Any(known => PullRequestUrl.Same(known, url))
                ? held with { Watched = [.. held.Watched.Where(known => !PullRequestUrl.Same(known, url))] }
                : null);

    public async Task<bool> HasSentAsync(string cardKey, string dedupeKey, CancellationToken cancellationToken) =>
        (await GetAsync(cardKey, cancellationToken).ConfigureAwait(false)).Sent.Contains(dedupeKey, StringComparer.Ordinal);

    public Task MarkSentAsync(string cardKey, string dedupeKey, CancellationToken cancellationToken) =>
        ChangeAsync(cardKey, cancellationToken, held =>
            held.Sent.Contains(dedupeKey, StringComparer.Ordinal)
                ? null
                : held with { Sent = [.. held.Sent.Append(dedupeKey).TakeLast(MaxSentKeys)] });

    /// <summary>Forgets what is held for cards no longer on the board, so a card deleted and made again starts clean.</summary>
    public void Retain(IReadOnlyCollection<string> cardKeys)
    {
        HashSet<string> kept = new(cardKeys, StringComparer.OrdinalIgnoreCase);

        foreach (string held in _cards.Keys)
        {
            if (!kept.Contains(held))
            {
                _cards.TryRemove(held, out _);
            }
        }
    }

    private async Task<bool> ChangeAsync(
        string cardKey, CancellationToken cancellationToken, Func<EventsCardData, EventsCardData?> change)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            EventsCardData held = await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);

            if (change(held) is not { } changed)
            {
                return false;
            }

            await _data.WriteAsync(cardKey, Section, changed, cancellationToken).ConfigureAwait(false);
            _cards[cardKey] = changed;

            return true;
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task<EventsCardData> LoadAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_cards.TryGetValue(cardKey, out EventsCardData? held))
        {
            return held;
        }

        EventsCardData? read = await _data.ReadAsync<EventsCardData>(cardKey, Section, cancellationToken).ConfigureAwait(false);
        EventsCardData loaded = new(read?.Watched ?? [], read?.Sent ?? []);

        _cards[cardKey] = loaded;

        return loaded;
    }
}
