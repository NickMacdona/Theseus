using System.Text;

namespace Theseus.Core.Inbox;

/// <summary>The limits on what a session may put in the inbox, and the short forms lists show.</summary>
public static class InboxText
{
    /// <summary>A question or step is stored whole up to this length; longer is refused, never cut.</summary>
    public const int MaxTextLength = 20_000;

    public const int MaxAnswerLength = 20_000;

    public const int MaxOptions = 8;

    public const int MaxOptionLength = 40;

    /// <summary>The longest first line a list shows before it is cut.</summary>
    public const int FirstLineLength = 120;

    public const int GistWords = 8;

    public const int GistLength = 60;

    /// <summary>Trimmed, whitespace runs collapsed to one space, upper-cased: two texts are the same question when these match.</summary>
    public static string Normalise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return Collapse(text).ToUpperInvariant();
    }

    /// <summary>The first line with any text, whitespace collapsed, cut to <see cref="FirstLineLength"/>.</summary>
    public static string FirstLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string line = text.Split('\n').Select(Collapse).FirstOrDefault(candidate => candidate.Length > 0) ?? string.Empty;

        return Cut(line, FirstLineLength);
    }

    /// <summary>The first few words of the first line, to name an item in a message.</summary>
    public static string Gist(string text)
    {
        string[] words = FirstLine(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string gist = string.Join(' ', words.Take(GistWords));

        if (gist.Length > GistLength)
        {
            return Cut(gist, GistLength);
        }

        return words.Length > GistWords ? gist + "..." : gist;
    }

    /// <summary>Why a session's text cannot be recorded, or null when it can.</summary>
    public static string? RefuseText(string? text, string what)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return $"The {what} is empty.";
        }

        return text.Length > MaxTextLength
            ? $"The {what} is {text.Length} characters; the most the inbox holds is {MaxTextLength}."
            : null;
    }

    public static string? RefuseOptions(IReadOnlyList<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Count > MaxOptions)
        {
            return $"There are {options.Count} options; the most is {MaxOptions}.";
        }

        if (options.FirstOrDefault(string.IsNullOrWhiteSpace) is not null)
        {
            return "An option is empty.";
        }

        if (options.FirstOrDefault(option => option.Trim().Length > MaxOptionLength) is { } tooLong)
        {
            return $"The option '{Cut(tooLong.Trim(), MaxOptionLength)}' is longer than {MaxOptionLength} characters.";
        }

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        return options.FirstOrDefault(option => !seen.Add(option.Trim())) is { } repeated
            ? $"The option '{repeated.Trim()}' is given twice."
            : null;
    }

    private static string Collapse(string text)
    {
        StringBuilder builder = new(text.Length);
        bool space = false;

        foreach (char character in text.Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                space = true;

                continue;
            }

            if (space && builder.Length > 0)
            {
                builder.Append(' ');
            }

            space = false;
            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string Cut(string text, int length) =>
        text.Length <= length ? text : text[..(length - 3)].TrimEnd() + "...";
}
