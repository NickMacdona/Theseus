namespace Theseus.Model.Sessions;

/// <summary>Tidies a console title into something that can be shown and compared.</summary>
public static class ConsoleTitle
{
    /// <summary>
    /// Strips the leading activity glyph a session animates while it works, so a title is stable
    /// enough to match a terminal tab against and does not flicker when shown.
    /// </summary>
    public static string Clean(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> span = title.AsSpan().Trim();
        int start = 0;

        while (start < span.Length && !char.IsLetterOrDigit(span[start]))
        {
            start++;
        }

        return start >= span.Length ? span.ToString() : span[start..].ToString();
    }

    /// <summary>Whether a console title and a tab title name the same session.</summary>
    public static bool Matches(string? consoleTitle, string? tabTitle)
    {
        string console = Clean(consoleTitle);
        string tab = Clean(tabTitle);

        return console.Length > 0
               && tab.Length > 0
               && string.Equals(console, tab, StringComparison.OrdinalIgnoreCase);
    }
}
