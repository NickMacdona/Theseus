using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Which issue one card was on, moment by moment, from its sessions' start and stop marks. The same rule as
/// <see cref="IssueTimeCalculator"/>, so the Time window and time_for give an issue the same time: the issue most recently
/// started by any of the card's sessions that has not since stopped or moved on.
/// </summary>
public static class IssueTimeline
{
    /// <summary>The card's issue spans, in order. A start nobody stopped runs until <paramref name="now"/>.</summary>
    public static IReadOnlyList<IssueSpan> For(IEnumerable<WorkMark> marks, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(marks);

        var ordered = marks.OrderBy(mark => mark.At).ToList();
        var active = new Dictionary<string, (string Issue, DateTimeOffset Since)>(StringComparer.OrdinalIgnoreCase);
        var spans = new List<IssueSpan>();

        for (var index = 0; index < ordered.Count; index++)
        {
            var mark = ordered[index];

            if (mark.Kind == WorkMarkKind.Start && !string.IsNullOrWhiteSpace(mark.Issue))
            {
                active[mark.SessionId] = (mark.Issue, mark.At);
            }
            else
            {
                active.Remove(mark.SessionId);
            }

            var current = active.Values.OrderByDescending(entry => entry.Since).Select(entry => entry.Issue).FirstOrDefault();
            var end = index + 1 < ordered.Count ? ordered[index + 1].At : now;

            if (current is not null && end > mark.At)
            {
                spans.Add(new IssueSpan(mark.At, end, current));
            }
        }

        return spans;
    }
}
