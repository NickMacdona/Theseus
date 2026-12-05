using System.Text;

namespace Theseus.Model.Projects;

/// <summary>The Markdown an overview report is written in, built up part by part.</summary>
public sealed class OverviewMarkdown
{
    private readonly StringBuilder _text = new();

    /// <summary>A heading.</summary>
    public OverviewMarkdown Heading(int level, string text) => Block($"{new string('#', level)} {text}");

    /// <summary>A paragraph, or any block written as it is.</summary>
    public OverviewMarkdown Block(string text)
    {
        _text.Append(text.TrimEnd()).Append("\n\n");

        return this;
    }

    /// <summary>A bulleted list, one item per line given; nothing when there are none.</summary>
    public OverviewMarkdown Bullets(IEnumerable<string> items)
    {
        List<string> lines = [.. items.Select(item => $"- {OneLine(item)}")];

        return lines.Count == 0 ? this : Block(string.Join('\n', lines));
    }

    /// <summary>A fenced block, its fence longer than any run of backticks inside it.</summary>
    public OverviewMarkdown Fenced(string language, string text)
    {
        int longest = 0;
        int run = 0;

        foreach (char each in text)
        {
            run = each == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        string fence = new('`', Math.Max(3, longest + 1));

        return Block($"{fence}{language}\n{text.TrimEnd()}\n{fence}");
    }

    /// <summary>A table; nothing when it has no rows.</summary>
    public OverviewMarkdown Table(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        List<string> lines = [.. rows.Select(Row)];

        if (lines.Count == 0)
        {
            return this;
        }

        return Block(string.Join('\n', [Row(header), $"|{string.Concat(header.Select(_ => "---|"))}", .. lines]));
    }

    /// <summary>A path as inline code.</summary>
    public string Code(string text) => $"`{text.Replace("`", "'", StringComparison.Ordinal)}`";

    /// <summary>The text written so far.</summary>
    public override string ToString() => _text.ToString().TrimEnd() + "\n";

    private static string Row(IReadOnlyList<string> cells) =>
        $"| {string.Join(" | ", cells.Select(cell => OneLine(cell).Replace("|", @"\|",StringComparison.Ordinal)))} |";

    private static string OneLine(string text) => text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Trim();
}
