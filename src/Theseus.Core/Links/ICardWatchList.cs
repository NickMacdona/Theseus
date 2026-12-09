using Theseus.Core.Events;

namespace Theseus.Core.Links;

/// <summary>Which pull requests each card watches. Read from a feed handler, so it must answer from memory.</summary>
public interface ICardWatchList
{
    IReadOnlyList<CardWatch> Cards { get; }

    CardWatch? Find(string cardKey);
}

public sealed class WatchBookList(WatchBook book) : ICardWatchList
{
    public IReadOnlyList<CardWatch> Cards => book.Cards;

    public CardWatch? Find(string cardKey) => book.Find(cardKey);
}
