using System.Globalization;
using System.Text;
using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Copy as worklog text: one line per issue per day, on the clock the owner chooses each time,
/// to paste into a session that logs the worklog. Theseus holds no Jira credential and writes nothing to Jira itself
/// (decision 3). Time under no issue is said, not dropped.
/// </summary>
public static class WorklogText
{
    /// <summary>The lines for a set of intervals, on one clock.</summary>
    public static string For(IEnumerable<TimeFact> facts, AttentionKind kind, bool attendedNotMeasured)
    {
        ArgumentNullException.ThrowIfNull(facts);

        string clock = kind == AttentionKind.Attended ? "attended" : "machine";
        List<TimeFact> chosen = facts.Where(fact => fact.Kind == kind).ToList();
        StringBuilder text = new StringBuilder();

        if (kind == AttentionKind.Attended && attendedNotMeasured)
        {
            text.AppendLine("Attended time is not measured over this range, so these figures are not a full record.");
        }

        foreach (IGrouping<string, TimeFact>? issue in chosen.Where(fact => fact.Issue is not null)
                     .GroupBy(fact => fact.Issue!, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            foreach (IGrouping<DateOnly, TimeFact>? day in issue.GroupBy(fact => fact.Day).OrderBy(group => group.Key))
            {
                string cards = string.Join(", ", day.Select(fact => fact.CardTitle).Distinct(StringComparer.OrdinalIgnoreCase));
                text.Append(issue.Key).Append('\t')
                    .Append(day.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(DayReportMarkdown.Length(TimeSpan.FromHours(day.Sum(fact => fact.Hours)))).Append('\t')
                    .Append(clock).Append(" time; ").AppendLine(cards);
            }
        }

        double untracked = chosen.Where(fact => fact.Issue is null).Sum(fact => fact.Hours);

        if (untracked > 0)
        {
            text.Append("Not under an issue: ").Append(DayReportMarkdown.Length(TimeSpan.FromHours(untracked)))
                .Append(' ').Append(clock).AppendLine(" time.");
        }

        return text.Length == 0 ? $"No {clock} time in the rows chosen." : text.ToString();
    }
}
