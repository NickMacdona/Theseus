namespace Theseus.Core.Notes;

/// <summary>The card a note is addressed to, or why there is not exactly one.</summary>
public sealed record CardResolution(NoteCard? Card, string? Error)
{
    /// <summary>An exact key first, then a title that matches one card and only one, ignoring case.</summary>
    public static CardResolution Resolve(IReadOnlyList<NoteCard> cards, string? to)
    {
        ArgumentNullException.ThrowIfNull(cards);

        string wanted = to?.Trim() ?? string.Empty;

        if (wanted.Length == 0)
        {
            return new CardResolution(null, "No card was named. 'to' takes a card key or a card's exact title.");
        }

        if (cards.FirstOrDefault(card => string.Equals(card.Key, wanted, StringComparison.Ordinal)) is { } byKey)
        {
            return new CardResolution(byKey, null);
        }

        List<NoteCard> byTitle = [.. cards.Where(card => string.Equals(card.Title.Trim(), wanted, StringComparison.OrdinalIgnoreCase))];

        return byTitle.Count switch
        {
            1 => new CardResolution(byTitle[0], null),
            0 => new CardResolution(null,
                $"No card has the key or title '{wanted}'. Cards: {Candidates(cards.Where(card => !card.IsArchived))}."),
            _ => new CardResolution(null,
                $"{byTitle.Count} cards have the title '{wanted}'. Name one by its key: {Candidates(byTitle)}."),
        };
    }

    private static string Candidates(IEnumerable<NoteCard> cards)
    {
        List<string> listed = [.. cards.Select(card => $"{card.Key} (\"{card.Title}\")")];

        return listed.Count == 0 ? "none" : string.Join(", ", listed);
    }
}
