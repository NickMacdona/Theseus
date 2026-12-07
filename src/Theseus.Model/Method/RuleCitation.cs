using System.Text.RegularExpressions;

namespace Theseus.Model.Method;

/// <summary>
/// Splits a rule from the citation that closes it, such as "(stop-timing P1; agents wrote estimates twice.)": a bracket
/// at the end of a line that names a lesson, an acceptance criterion or a date. The session rules strip the same
/// citations, so a rule here reads as sessions are given it.
/// </summary>
public sealed partial class RuleCitation
{
    /// <summary>The text without its citations, and the citations joined, or null when there are none.</summary>
    public (string Text, string? Citation) Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        List<string> citations = [];
        string without = Citation().Replace(text.ReplaceLineEndings("\n"), match =>
        {
            citations.Add(match.Value.Trim()[1..^1].Trim());

            return string.Empty;
        });

        return (without.Trim(), citations.Count == 0 ? null : string.Join("; ", citations));
    }

    [GeneratedRegex(@"\s+\((?:[^()]|\([^()]*\))*?(?:\bP\d+\b|\bAC \d+|\b\d{4}-\d{2}-\d{2}\b)(?:[^()]|\([^()]*\))*?\)(?=\n|$)")]
    private static partial Regex Citation();
}
