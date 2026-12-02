using Theseus.Model.Reporting;

namespace Theseus.App.ViewModels;

/// <summary>The rows the standup window draws for one tab, in the order the copied text reads.</summary>
public static class StandupRows
{
    /// <summary>The rows of a tab.</summary>
    public static IReadOnlyList<StandupRow> For(StandupReport report, StandupTab tab)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(tab);

        List<StandupRow> rows = [.. report.Notices.Select(notice => new StandupRow(StandupRowKind.Notice, notice.Text, notice.Source))];
        var projects = tab.IsSummary ? []
            : tab.IsAll ? report.Projects
            : report.Projects.Where(project => string.Equals(project.Name, tab.Project, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var project in projects.Where(project => project.Moved))
        {
            rows.Add(new StandupRow(StandupRowKind.Project, project.Title.ToUpperInvariant(),
                project.Name is null ? "board: cards in no project" : $"board: project {project.Name}"));
            rows.AddRange(project.Items.SelectMany(Item));

            if (project.Untracked.Count > 0)
            {
                rows.Add(new StandupRow(StandupRowKind.Section, StandupProject.UntrackedTitle, "cards whose movement names no single work item"));
                rows.AddRange(project.Untracked.SelectMany(Item));
            }
        }

        var summary = (tab.IsSummary || tab.IsAll ? report.Projects : projects).SelectMany(project => project.Summary).ToList();

        if (summary.Count > 0)
        {
            rows.Add(new StandupRow(StandupRowKind.Section, "Summary", "each project's file now, and the journal's ticks"));
            rows.AddRange(summary.Select(line => new StandupRow(StandupRowKind.Summary, line.Text, line.Source)));
        }

        return rows;
    }

    private static IEnumerable<StandupRow> Item(StandupItem item)
    {
        var heading = item.Heading;

        yield return heading.Url is null
            ? new StandupRow(StandupRowKind.Item, heading.Title is null ? heading.Label : $"{heading.Label}: {heading.Title}", heading.Source)
            : new StandupRow(StandupRowKind.Item, heading.Title is null ? string.Empty : $": {heading.Title}", heading.Source, heading.Url, heading.Label);

        foreach (var line in (item.Now is null ? [] : new[] { item.Now }).Concat(item.Objectives))
        {
            yield return new StandupRow(StandupRowKind.Status, line.Text, line.Source);
        }

        foreach (var part in item.Parts)
        {
            foreach (var line in part.Lines)
            {
                yield return new StandupRow(StandupRowKind.Line, part.Name is null ? $"• {line.Text}" : $"• {part.Name}: {line.Text}", line.Source);
            }
        }
    }
}
