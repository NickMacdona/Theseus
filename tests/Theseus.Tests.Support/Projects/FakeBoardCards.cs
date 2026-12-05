using Theseus.Model.Domain;
using Theseus.Model.Projects.UseCases;

namespace Theseus.Tests.Projects;

/// <summary>The board's cards as a project's start, stop and close see them, held in memory: a key, a workstream and whether a session is open.</summary>
public sealed class FakeBoardCards
{
    private readonly Dictionary<string, Workstream> _cards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The keys of the cards with a session open.</summary>
    public HashSet<string> Live { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Puts a plain card on the board.</summary>
    public FakeBoardCards With(string key)
    {
        _cards[key] = ProjectCards.Card(key);

        return this;
    }

    /// <summary>The card with a key, or null when none is on the board.</summary>
    public CardOnBoard? Card(string key) =>
        _cards.TryGetValue(key, out Workstream? workstream) ? new CardOnBoard(workstream, Live.Contains(key)) : null;

    /// <summary>Archives a card, as its Archive does.</summary>
    public void Archive(string key) => _cards[key] = _cards[key].Archive();

    /// <summary>Restores archived cards by key.</summary>
    public void Restore(IReadOnlyCollection<string> keys)
    {
        foreach (string key in keys.Where(_cards.ContainsKey))
        {
            _cards[key] = _cards[key].Unarchive();
        }
    }

    /// <summary>The keys of the archived cards, in order.</summary>
    public IReadOnlyList<string> Archived => [.. _cards.Values.Where(card => card.IsArchived).Select(card => card.Key).Order()];
}
