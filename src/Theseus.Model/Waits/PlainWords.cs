using System.Text.RegularExpressions;

namespace Theseus.Model.Waits;

/// <summary>
/// Theseus's own words and what each means in plain terms (1.6b point 3b, Nigel 2026-11-27: "it's not clear what a
/// breaker is in this context"). None stands alone on a wait: where one appears its meaning is said beside it.
/// </summary>
public static class PlainWords
{
    /// <summary>Each term, and the words said beside it.</summary>
    public static IReadOnlyList<(string Term, string Meaning)> Glossary { get; } =
    [
        ("breaker", "paused after several runs in a row with no progress, to save time and money"),
        ("holdout", "independent test cases kept apart from the code, so whoever builds it cannot see them"),
        ("scenario", "an independent test case kept apart from the code"),
        ("verifier", "the session that runs the independent check"),
        ("piece", "a part of the project's work"),
        ("gate", "a point where work waits for your approval"),
        ("spec", "the plan of what will be built"),
        ("lens", "a way of grouping the project view"),
        ("duty", "a job Theseus runs on a schedule"),
        ("ticket", "an issue in the tracker"),
    ];

    /// <summary>The terms a text uses without their meaning beside them.</summary>
    public static IReadOnlyList<string> Unexplained(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return [.. Glossary.Where(entry => Uses(text, entry.Term) && !text.Contains(entry.Meaning, StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.Term)];
    }

    /// <summary>Whether a text uses any of the terms, explained or not: answer buttons use none.</summary>
    public static bool UsesAny(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return Glossary.Any(entry => Uses(text, entry.Term));
    }

    /// <summary>
    /// The text with each term it leaves unexplained followed, at its first use, by its meaning in brackets: so words
    /// raised elsewhere, such as a session's reason for being blocked, still read plainly.
    /// </summary>
    public static string Explain(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (string term in Unexplained(text))
        {
            string meaning = Glossary.First(entry => entry.Term == term).Meaning;
            Match first = Term(term).Match(text);
            int end = first.Index + first.Length;

            text = $"{text[..end]} ({meaning}){text[end..]}";
        }

        return text;
    }

    private static bool Uses(string text, string term) => Term(term).IsMatch(text);

    // The word and its plurals and joined forms ("breakers", "holdout's", "verifiers"), never inside another word.
    private static Regex Term(string term) => new($@"\b{Regex.Escape(term)}(s|'s|es)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
