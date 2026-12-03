using System.Globalization;
using System.Text;

namespace Theseus.Model.Reporting;

/// <summary>
/// The standup as plain text, for Copy as text (1.10, criterion 19): it reads aloud as it is and pastes cleanly into a chat,
/// so it has no Markdown markers, writes URLs out, and gives one paragraph per item.
/// </summary>
public static class StandupText
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>The whole report.</summary>
    public static string Of(StandupReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        StringBuilder text = Header(report);

        foreach (StandupProject? project in report.Projects.Where(project => project.Moved))
        {
            Project(text, project);
        }

        Summary(text, report.Projects);

        return text.ToString();
    }

    /// <summary>The header and one project, as its tab shows it.</summary>
    public static string OfProject(StandupReport report, string? project)
    {
        ArgumentNullException.ThrowIfNull(report);

        StringBuilder text = Header(report);
        List<StandupProject> shown = report.Projects.Where(each => string.Equals(each.Name, project, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (StandupProject? each in shown)
        {
            Project(text, each);
        }

        Summary(text, shown);

        return text.ToString();
    }

    /// <summary>The header and the summary, as the Summary tab shows it.</summary>
    public static string OfSummary(StandupReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        StringBuilder text = Header(report);
        Summary(text, report.Projects);

        return text.ToString();
    }

    /// <summary>"Morning standup, Friday 27 November 2026".</summary>
    public static string Title(StandupReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return $"Morning standup, {report.Span.Day.ToString("dddd d MMMM yyyy", English)}";
    }

    /// <summary>"Since Thursday 26 November 00:00, up to 09:00 today."</summary>
    public static string Since(StandupReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        DateTimeOffset from = TimeZoneInfo.ConvertTime(report.Span.From, report.Zone);
        DateTimeOffset to = TimeZoneInfo.ConvertTime(report.Span.To, report.Zone);
        string end = report.Span.IsToday ? $"{to.ToString("HH:mm", English)} today" : to.ToString("dddd d MMMM HH:mm", English);

        return $"Since {from.ToString("dddd d MMMM HH:mm", English)}, up to {end}.";
    }

    private static StringBuilder Header(StandupReport report)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine(Title(report));
        text.AppendLine(Since(report));

        foreach (StandupLine notice in report.Notices)
        {
            text.AppendLine(notice.Text);
        }

        return text;
    }

    private static void Project(StringBuilder text, StandupProject project)
    {
        text.AppendLine().AppendLine(project.Title.ToUpper(English));

        foreach (StandupItem item in project.Items)
        {
            Item(text, item);
        }

        if (project.Untracked.Count > 0)
        {
            text.AppendLine().AppendLine(StandupProject.UntrackedTitle);

            foreach (StandupItem item in project.Untracked)
            {
                Item(text, item);
            }
        }
    }

    private static void Item(StringBuilder text, StandupItem item)
    {
        text.AppendLine().AppendLine(item.Heading.Title is null ? item.Heading.Label : $"{item.Heading.Label}: {item.Heading.Title}");

        if (item.Heading.Url is { } url)
        {
            text.AppendLine(url);
        }

        if (item.Now is { } now)
        {
            text.AppendLine(now.Text);
        }

        foreach (StandupLine objective in item.Objectives)
        {
            text.AppendLine(objective.Text);
        }

        foreach (StandupPart part in item.Parts)
        {
            foreach (StandupLine line in part.Lines)
            {
                text.AppendLine(part.Name is null ? $"- {line.Text}" : $"- {part.Name}: {line.Text}");
            }
        }
    }

    private static void Summary(StringBuilder text, IReadOnlyList<StandupProject> projects)
    {
        List<StandupLine> lines = projects.SelectMany(project => project.Summary).ToList();

        if (lines.Count == 0)
        {
            return;
        }

        text.AppendLine().AppendLine("SUMMARY");

        foreach (StandupLine? line in lines)
        {
            text.AppendLine(line.Text);
        }
    }
}
