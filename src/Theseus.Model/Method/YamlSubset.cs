using System.Text;
using System.Text.RegularExpressions;

namespace Theseus.Model.Method;

/// <summary>
/// Reads the part of YAML the method's pipelines are written in: maps and lists by indentation, inline lists and maps,
/// folded text after <c>&gt;</c>, and comments. Anything else is refused with its line rather than guessed at.
/// </summary>
public sealed partial class YamlSubset
{
    private readonly List<YamlLine> _lines;
    private int _at;

    /// <summary>A reader over a document's text.</summary>
    /// <exception cref="MethodFormatException">A line is indented with a tab.</exception>
    public YamlSubset(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string[] raw = text.ReplaceLineEndings("\n").Split('\n');
        _lines = [];

        for (int index = 0; index < raw.Length; index++)
        {
            string line = raw[index].TrimEnd();
            int indent = line.Length - line.TrimStart(' ').Length;

            if (indent < line.Length && line[indent] == '\t')
            {
                throw new MethodFormatException(index + 1, "a tab is used to indent, where YAML needs spaces");
            }

            _lines.Add(new YamlLine(index + 1, indent, line[indent..]));
        }
    }

    /// <summary>The document's top map.</summary>
    /// <exception cref="MethodFormatException">The text is outside the subset, or not a map.</exception>
    public YamlMap Read()
    {
        _at = 0;
        SkipEmpty();

        if (AtEnd)
        {
            return new YamlMap(1, []);
        }

        YamlLine first = Current;

        if (first.Indent != 0 || first.IsItem)
        {
            throw new MethodFormatException(first.Number, "the file should start with a name and a value, such as 'name: feature'");
        }

        YamlMap map = Map(0);
        SkipEmpty();

        return AtEnd ? map : throw new MethodFormatException(Current.Number, "this line is indented less than the lines it belongs with");
    }

    private bool AtEnd => _at >= _lines.Count;

    private YamlLine Current => _lines[_at];

    private void SkipEmpty()
    {
        while (!AtEnd && Current.IsEmpty)
        {
            _at++;
        }
    }

    private object? Block(int indent)
    {
        SkipEmpty();

        return Current.IsItem ? List(indent) : Map(indent);
    }

    private YamlMap Map(int indent)
    {
        int first = Current.Number;
        List<KeyValuePair<string, object?>> entries = [];

        while (true)
        {
            SkipEmpty();

            if (AtEnd || Current.Indent < indent)
            {
                break;
            }

            YamlLine line = Current;

            if (line.Indent > indent)
            {
                throw new MethodFormatException(line.Number, "this line is indented more than the one before it");
            }

            if (line.IsItem)
            {
                throw new MethodFormatException(line.Number, "a list item where a name and a value were expected");
            }

            entries.Add(Entry(line, indent));
        }

        return new YamlMap(first, entries);
    }

    private KeyValuePair<string, object?> Entry(YamlLine line, int indent)
    {
        Match key = KeyLine().Match(line.Content);

        if (!key.Success)
        {
            throw new MethodFormatException(line.Number, "a line with no 'name: value'");
        }

        string name = key.Groups[1].Value;
        string rest = key.Groups[2].Value.Trim();
        _at++;

        if (rest is ">" or ">-" or "|" or "|-")
        {
            return new KeyValuePair<string, object?>(name, Folded(indent, rest.StartsWith('|')));
        }

        if (rest.Length > 0)
        {
            return new KeyValuePair<string, object?>(name, Scalar(WithoutComment(rest), line.Number));
        }

        SkipEmpty();

        if (!AtEnd && (Current.Indent > indent || (Current.Indent == indent && Current.IsItem)))
        {
            return new KeyValuePair<string, object?>(name, Block(Current.Indent));
        }

        return new KeyValuePair<string, object?>(name, null);
    }

    private List<object?> List(int indent)
    {
        List<object?> items = [];

        while (true)
        {
            SkipEmpty();

            if (AtEnd || Current.Indent != indent || !Current.IsItem)
            {
                if (!AtEnd && Current.Indent > indent)
                {
                    throw new MethodFormatException(Current.Number, "this line is indented more than the one before it");
                }

                break;
            }

            YamlLine line = Current;
            string item = line.Content.Length > 1 ? line.Content[2..].TrimStart() : string.Empty;
            int itemIndent = indent + (line.Content.Length - item.Length);

            if (item.Length == 0)
            {
                _at++;
                SkipEmpty();
                items.Add(!AtEnd && Current.Indent > indent ? Block(Current.Indent) : null);
            }
            else if (KeyLine().IsMatch(item))
            {
                _lines[_at] = new YamlLine(line.Number, itemIndent, item);
                items.Add(Map(itemIndent));
            }
            else
            {
                _at++;
                items.Add(Scalar(WithoutComment(item), line.Number));
            }
        }

        return items;
    }

    private string Folded(int indent, bool literal)
    {
        StringBuilder text = new StringBuilder();

        while (!AtEnd && (Current.Content.Length == 0 || Current.Indent > indent))
        {
            string content = Current.Content;
            _at++;

            if (content.Length == 0)
            {
                text.Append('\n');
            }
            else if (literal || text.Length == 0 || text[^1] == '\n')
            {
                text.Append(content).Append(literal ? "\n" : string.Empty);
            }
            else
            {
                text.Append(' ').Append(content);
            }
        }

        return text.ToString().Trim();
    }

    private static object? Scalar(string text, int line)
    {
        if (text.StartsWith('['))
        {
            return text.EndsWith(']')
                ? Split(text[1..^1], line).Select(item => Scalar(item, line)).ToList()
                : throw new MethodFormatException(line, "a list that opens with '[' and does not close");
        }

        if (text.StartsWith('{'))
        {
            if (!text.EndsWith('}'))
            {
                throw new MethodFormatException(line, "a map that opens with '{' and does not close");
            }

            List<KeyValuePair<string, object?>> entries = [];

            foreach (string part in Split(text[1..^1], line))
            {
                Match key = KeyLine().Match(part);

                if (!key.Success)
                {
                    throw new MethodFormatException(line, $"'{part}' is not a 'name: value' inside '{{ }}'");
                }

                entries.Add(new KeyValuePair<string, object?>(key.Groups[1].Value, Scalar(key.Groups[2].Value.Trim(), line)));
            }

            return new YamlMap(line, entries);
        }

        if (text.Length >= 2 && (text[0] == '"' || text[0] == '\'') && text[^1] == text[0])
        {
            return text[1..^1];
        }

        return text.Length == 0 || text == "null" || text == "~" ? null : text;
    }

    private static List<string> Split(string text, int line)
    {
        List<string> parts = [];
        int depth = 0;
        int start = 0;

        for (int index = 0; index < text.Length; index++)
        {
            char each = text[index];
            depth += each is '[' or '{' or '(' ? 1 : each is ']' or '}' or ')' ? -1 : 0;

            if (depth < 0)
            {
                throw new MethodFormatException(line, "a bracket closes that was never opened");
            }

            if (each == ',' && depth == 0)
            {
                parts.Add(text[start..index].Trim());
                start = index + 1;
            }
        }

        string last = text[start..].Trim();

        if (last.Length > 0 || parts.Count > 0)
        {
            parts.Add(last);
        }

        return parts;
    }

    private static string WithoutComment(string text)
    {
        int comment = text.IndexOf(" #", StringComparison.Ordinal);

        return comment < 0 ? text : text[..comment].TrimEnd();
    }

    [GeneratedRegex(@"^([A-Za-z_][A-Za-z0-9_-]*):(?:\s+(.*)|\s*)$")]
    private static partial Regex KeyLine();
}
