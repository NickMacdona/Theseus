using Theseus.Model.Domain;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// The old day report's per-card Open figure for each day of a range, worked out by <see cref="DayReport"/> itself, so the
/// Today view matches the old report by construction while the two are checked side by side (SUGGESTIONS.md section 2).
/// </summary>
public static class OpenTimeBuilder
{
    /// <summary>Each card's open time on each day from <paramref name="first"/> to <paramref name="last"/>, up to today.</summary>
    public static IReadOnlyList<OpenTime> For(
        DateOnly first,
        DateOnly last,
        IReadOnlyList<SessionRun> runs,
        IReadOnlyList<Workstream> cards,
        Func<string, bool> isLive,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(isLive);

        DateOnly today = DateOnly.FromDateTime(now.DateTime);
        Dictionary<string, Workstream> byKey = cards.GroupBy(card => card.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        List<OpenTime> open = new List<OpenTime>();

        for (DateOnly day = first; day <= last && day <= today; day = day.AddDays(1))
        {
            foreach (DayReportEntry entry in DayReport.For(day, runs, cards, _ => false, isLive, now))
            {
                Workstream? card = byKey.GetValueOrDefault(entry.WorkstreamKey);
                open.Add(new OpenTime(entry.WorkstreamKey, entry.Title, card?.Project, card?.Area, day, entry.Worked));
            }
        }

        return open;
    }
}
