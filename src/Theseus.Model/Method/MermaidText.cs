using System.Text;

namespace Theseus.Model.Method;

/// <summary>Text made safe for a Mermaid label, and wrapped so a box stays narrow.</summary>
/// <param name="width">The longest line a label has before it wraps.</param>
public sealed class MermaidText(int width = 44)
{
    /// <summary>The text as a quoted label: quotes and angle brackets escaped, wrapped at word boundaries.</summary>
    public string Label(params string[] lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        return "\"" + string.Join("<br/>", lines.Where(line => line.Length > 0).SelectMany(Wrapped).Select(Escaped)) + "\"";
    }

    /// <summary>The text cut at a word boundary to at most <paramref name="most"/> characters, with an ellipsis when cut.</summary>
    public string Shortened(string text, int most)
    {
        ArgumentNullException.ThrowIfNull(text);

        string single = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (single.Length <= most)
        {
            return single;
        }

        int cut = single.LastIndexOf(' ', most);

        return single[..(cut > 0 ? cut : most)].TrimEnd(',', ';', ':') + "…";
    }

    private IEnumerable<string> Wrapped(string line)
    {
        StringBuilder current = new StringBuilder();

        foreach (string word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > width)
            {
                yield return current.ToString();
                current.Clear();
            }

            current.Append(current.Length > 0 ? " " : string.Empty).Append(word);
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    private static string Escaped(string text) => text
        .Replace("\"", "#quot;", StringComparison.Ordinal)
        .Replace("<", "#lt;", StringComparison.Ordinal)
        .Replace(">", "#gt;", StringComparison.Ordinal);
}
