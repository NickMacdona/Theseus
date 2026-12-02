using System.Text.RegularExpressions;

namespace Theseus.Model.Questions;

/// <summary>
/// Which card a code in a session's question names (Nigel, 2026-12-02: "W1 seems to be a hyperlink, but it just appears
/// to flash some sort of border rectangle"): a card of the asking card's own project whose whole title is the code, or none.
/// A code inside a longer title, or naming a card of the project that happens to be open, names nothing, so a link never
/// leads somewhere the question did not mean.
/// </summary>
public sealed partial class QuestionCardCodes
{
    private readonly IReadOnlyList<NamedCard> _cards;

    /// <summary>Creates the rule for one question.</summary>
    /// <param name="asker">The card that asked, and its project.</param>
    /// <param name="cards">The cards of the asker's project.</param>
    public QuestionCardCodes(QuestionAsker asker, IEnumerable<NamedCard> cards)
    {
        ArgumentNullException.ThrowIfNull(asker);
        ArgumentNullException.ThrowIfNull(cards);

        Asker = asker;
        _cards = [.. cards];
    }

    /// <summary>The card that asked, and its project.</summary>
    public QuestionAsker Asker { get; }

    /// <summary>The words of a question that may be card codes: a capital letter and a number, such as W1, H4 or T1.</summary>
    public Regex Tokens => Code();

    /// <summary>The card of the asker's project whose whole title is <paramref name="token"/>, or null.</summary>
    public NamedCard? Named(string token)
    {
        ArgumentNullException.ThrowIfNull(token);

        return _cards.FirstOrDefault(card => string.Equals(card.Title.Trim(), token, StringComparison.Ordinal));
    }

    [GeneratedRegex(@"\b[A-Z]\d+\b")]
    private static partial Regex Code();
}
