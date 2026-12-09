using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;

namespace Theseus.Core.Review;

/// <summary>
/// The board's watch list as the Events feature builds it, rebuilt here because Events does not
/// offer its own. The Events feature holds each card's registered addresses once read, so a fresh
/// read of its section each time is what sees an address a session registered since. Resolving a
/// prompt's pull requests reads git configuration and is kept while the card's prompt and
/// directories stay the same.
/// </summary>
public sealed class ReviewWatchers
{
    private readonly Func<Workstream, IReadOnlyList<PullRequestLink>> _resolve;
    private readonly ICardDataStore _data;
    private readonly Dictionary<string, (string Signature, IReadOnlyList<PullRequestLink> Links)> _resolved =
        new(StringComparer.OrdinalIgnoreCase);

    public ReviewWatchers(Func<Workstream, IReadOnlyList<PullRequestLink>> resolve, ICardDataStore data)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentNullException.ThrowIfNull(data);

        _resolve = resolve;
        _data = data;
    }

    /// <summary>Does file I/O: call off the UI thread, one call at a time.</summary>
    public async Task<IReadOnlyList<CardWatch>> BuildAsync(IReadOnlyList<Workstream> cards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);

        CardWatchStore store = new(_data);
        WatchBook book = new(store);

        book.Replace(await new WatchListBuilder(Resolve, _data, store).BuildAsync(cards, cancellationToken).ConfigureAwait(false));

        return book.Cards;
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
