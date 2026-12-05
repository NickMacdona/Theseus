using System.Globalization;
using System.Text.RegularExpressions;

namespace Theseus.Model.Markdown;

/// <summary>Reads Mermaid's message about a diagram that does not draw into plain words and the line it is about.</summary>
public sealed partial class DiagramErrorReading
{
    private static readonly string[] LineEnds = ["NL", "NEWLINE", "EOF"];

    /// <summary>Why the diagram does not draw, in plain words.</summary>
    /// <param name="diagram">The diagram's text.</param>
    /// <param name="message">Mermaid's message about it.</param>
    public DiagramProblem Read(string diagram, string message)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(message);

        string[] lines = diagram.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        if (message.Contains("No diagram type detected", StringComparison.OrdinalIgnoreCase)
            || message.Contains("UnknownDiagramError", StringComparison.Ordinal))
        {
            return new DiagramProblem(1, "the first line does not name a kind of diagram Mermaid knows", message);
        }

        int line = LineOf(message, lines);
        string text = lines[line - 1].Trim();

        if (message.StartsWith("Lexical error", StringComparison.OrdinalIgnoreCase))
        {
            return new DiagramProblem(line, "a character Mermaid does not expect there", message);
        }

        string got = Got().Match(message) is { Success: true } found ? found.Groups[1].Value : string.Empty;

        if (Unclosed(text))
        {
            return new DiagramProblem(line, "a bracket or quote that is not closed", message);
        }

        if (LineEnds.Contains(got, StringComparer.Ordinal))
        {
            return new DiagramProblem(line, EndsInArrow().IsMatch(text) ? "an arrow with nothing after it" : "the line ends where more was expected",
                message);
        }

        return new DiagramProblem(line, "Mermaid cannot read what is written there", message);
    }

    // The parser counts a line past the end when the text stops early, so the line is kept to one that exists.
    private static int LineOf(string message, string[] lines)
    {
        int count = Math.Max(1, lines.Length);

        while (count > 1 && string.IsNullOrWhiteSpace(lines[count - 1]))
        {
            count--;
        }

        if (OnLine().Match(message) is { Success: true } found
            && int.TryParse(found.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int line))
        {
            return Math.Clamp(line, 1, count);
        }

        return 1;
    }

    private static bool Unclosed(string text) =>
        text.Count(at => at == '[') > text.Count(at => at == ']')
        || text.Count(at => at == '(') > text.Count(at => at == ')')
        || text.Count(at => at == '{') > text.Count(at => at == '}') && !CrowsFoot().IsMatch(text)
        || text.Count(at => at == '"') % 2 == 1;

    [GeneratedRegex(@"on line (\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex OnLine();

    [GeneratedRegex(@"got '([^']*)'")]
    private static partial Regex Got();

    [GeneratedRegex(@"(-->|---|->>|-->>|->|--x|--o|==>|-\.->|-\.-|--\)|-\))\s*(\|[^|]*\|)?\s*$")]
    private static partial Regex EndsInArrow();

    [GeneratedRegex(@"[|}o]o?\{|\}[|o]")]
    private static partial Regex CrowsFoot();
}
