using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;

namespace Theseus.Core.Links;

/// <summary>
/// The board's watch list, worked out by this feature from the same card data the Events feature
/// reads, so links can be routed whether or not that feature is on. Rebuilt off the UI thread on
/// each refresh; read from memory everywhere else.
/// </summary>
public sealed class BoardWatchList : ICardWatchList
{
    private readonly ICardDataStore _data;
    private readonly Func<Workstream, IReadOnlyList<PullRequestLink>> _resolve;
    private readonly Dictionary<string, (string Signature, IReadOnlyList<PullRequestLink> Links)> _resolved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private IReadOnlyList<CardWatch> _cards = [];

    /// <param name="resolve">Finds the pull requests a card's prompt mentions and where they live.</param>
    public BoardWatchList(ICardDataStore data, Func<Workstream, IReadOnlyList<PullRequestLink>> resolve)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(resolve);

        _data = data;
        _resolve = resolve;
    }

    public IReadOnlyList<CardWatch> Cards
    {
        get
        {
            lock (_gate)
            {
                return _cards;
            }
        }
    }

    public CardWatch? Find(string cardKey) =>
        Cards.FirstOrDefault(card => string.Equals(card.Card, cardKey, StringComparison.OrdinalIgnoreCase));

    public async Task RefreshAsync(IReadOnlyList<Workstream> cards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);

        // A store of its own each time: the Events feature's store is the section's only writer and
        // holds what it read, so one kept here would never see an address a session registered since.
        CardWatchStore store = new(_data);
        WatchBook book = new(store);

        book.Replace(await new WatchListBuilder(Resolve, _data, store).BuildAsync(cards, cancellationToken).ConfigureAwait(false));

        lock (_gate)
        {
            _cards = book.Cards;
        }
    }

    private IReadOnlyList<PullRequestLink> Resolve(Workstream card)
    {
        string signature = string.Join('\n', [card.Prompt, card.WorkingDirectory, .. card.AddDirectories]);

        if (_resolved.TryGetValue(card.Key, out (string Signature, IReadOnlyList<PullRequestLink> Links) held) && held.Signature == signature)
        {
            return held.Links;
        }

        IReadOnlyList<PullRequestLink> links = _resolve(card);

        if (links.All(link => link.Url is not null))
        {
            _resolved[card.Key] = (signature, links);
        }

        return links;
    }
}
