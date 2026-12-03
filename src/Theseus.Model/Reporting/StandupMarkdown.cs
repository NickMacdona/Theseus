using System.Globalization;
using System.Text;

namespace Theseus.Model.Reporting;

/// <summary>
/// The standup as Markdown, for Export (1.10, criterion 20): headings per project and item, the item's key or pull request
/// linked, its lines as a list. Saved beside the day reports as <c>standup-yyyy-MM-dd.md</c>.
/// </summary>
public static class StandupMarkdown
{
    /// <summary>The file a day's standup is exported to by default.</summary>
    public static string FileName(DateOnly day) => $"standup-{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.md";

    /// <summary>The report as Markdown.</summary>
    public static string Of(StandupReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        StringBuilder text = new StringBuilder();
        text.AppendLine($"# {Escape(StandupText.Title(report))}").AppendLine().AppendLine(Escape(StandupText.Since(report)));

        foreach (StandupLine notice in report.Notices)
        {
            text.AppendLine().AppendLine($"> {Escape(notice.Text)}");
        }

        foreach (StandupProject? project in report.Projects.Where(project => project.Moved))
        {
            text.AppendLine().AppendLine($"## {Escape(project.Title)}");

            foreach (StandupItem item in project.Items)
            {
                Item(text, item, "###");
            }

            if (project.Untracked.Count > 0)
            {
                text.AppendLine().AppendLine($"### {StandupProject.UntrackedTitle}");

                foreach (StandupItem item in project.Untracked)
                {
                    Item(text, item, "####");
                }
            }
        }

        List<StandupLine> summary = report.Projects.SelectMany(project => project.Summary).ToList();

        if (summary.Count > 0)
        {
            text.AppendLine().AppendLine("## Summary").AppendLine();

            foreach (StandupLine? line in summary)
            {
                text.AppendLine($"- {Escape(line.Text)}");
            }
        }

        return text.ToString();
    }

    private static void Item(StringBuilder text, StandupItem item, string level)
    {
        string label = item.Heading.Url is { } url ? $"[{Escape(item.Heading.Label)}]({url})" : Escape(item.Heading.Label);
        text.AppendLine().AppendLine(item.Heading.Title is null ? $"{level} {label}" : $"{level} {label}: {Escape(item.Heading.Title)}").AppendLine();

        foreach (StandupLine? line in (item.Now is null ? [] : new[] { item.Now }).Concat(item.Objectives))
        {
            text.AppendLine($"{Escape(line.Text)}  ");
        }

        if (item.Now is not null || item.Objectives.Count > 0)
        {
            text.AppendLine();
        }

        foreach (StandupPart part in item.Parts)
        {
            foreach (StandupLine line in part.Lines)
            {
                text.AppendLine(part.Name is null ? $"- {Escape(line.Text)}" : $"- **{Escape(part.Name)}:** {Escape(line.Text)}");
            }
        }
    }

    private static string Escape(string text)
    {
        StringBuilder escaped = new StringBuilder(text.Length);

        foreach (char character in text)
        {
            if (character is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '#')
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }
}
