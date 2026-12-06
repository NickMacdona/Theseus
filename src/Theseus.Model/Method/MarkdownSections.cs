namespace Theseus.Model.Method;

/// <summary>Cuts a Markdown file at its headings of one level, leaving fenced code alone.</summary>
/// <param name="level">The heading level it cuts at: 2 for <c>## </c>.</param>
public sealed class MarkdownSections(int level)
{
    private readonly string _mark = new string('#', level) + " ";

    /// <summary>The sections of a text, the first being what comes before its first heading.</summary>
    public IReadOnlyList<MarkdownSection> Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        List<MarkdownSection> sections = [];
        string heading = string.Empty;
        int headingLine = 1;
        int start = 0;
        bool fenced = false;

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];

            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
            }

            if (!fenced && line.StartsWith(_mark, StringComparison.Ordinal))
            {
                sections.Add(Section(heading, lines, start, index, headingLine));
                heading = line[_mark.Length..].Trim();
                headingLine = index + 1;
                start = index + 1;
            }
        }

        sections.Add(Section(heading, lines, start, lines.Length, headingLine));

        return sections;
    }

    private static MarkdownSection Section(string heading, string[] lines, int start, int end, int headingLine) =>
        new(heading, string.Join('\n', lines[start..end]).Trim('\n'), headingLine, start + 1);
}
