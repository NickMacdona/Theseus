using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Turns the attention lines, with the ledger already merged in, into <see cref="TimeFact"/> rows (SUGGESTIONS.md section
/// 2). It builds on 7.3's records rather than around them: a line's own stamp files it where it was when written, its
/// own offset decides its day, and lock waits come out of machine time as they do for time_for. Read only: nothing is
/// written back.
/// </summary>
public static class TimeFactBuilder
{
    private const string ProjectPrefix = "project: ";
    private const string UnmatchedPrefix = "unmatched: ";

    /// <summary>Every fact the lines hold.</summary>
    /// <param name="intervals">attention.jsonl with the ledger merged in (<see cref="MachineTime.Merge"/>).</param>
    /// <param name="marks">work.jsonl.</param>
    /// <param name="waits">The lock waits, taken out of machine time.</param>
    /// <param name="cards">Every card, archived ones too, for titles, areas and roles.</param>
    /// <param name="memberOf">A card's project membership today, for lines written before 7.3 stamped them.</param>
    /// <param name="zone">The zone a line with no stamped offset is read in.</param>
    /// <param name="now">The present, which ends an issue nobody stopped.</param>
    public static IReadOnlyList<TimeFact> Build(
        IReadOnlyList<AttentionInterval> intervals,
        IReadOnlyList<WorkMark> marks,
        IReadOnlyList<LockWait> waits,
        IReadOnlyList<Workstream> cards,
        Func<string, ProjectMember?> memberOf,
        TimeZoneInfo zone,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(waits);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(memberOf);
        ArgumentNullException.ThrowIfNull(zone);

        Dictionary<string, Workstream> byKey = cards.GroupBy(card => card.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, IReadOnlyList<IssueSpan>> timelines = marks.GroupBy(mark => mark.Workstream, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => IssueTimeline.For(group, now), StringComparer.OrdinalIgnoreCase);
        ILookup<string, LockWait> waitsByCard = waits.Where(wait => wait.Workstream is not null)
            .ToLookup(wait => wait.Workstream!, StringComparer.OrdinalIgnoreCase);
        List<TimeFact> facts = new List<TimeFact>();

        foreach (AttentionInterval? interval in intervals.Where(interval => interval.End > interval.Start))
        {
            IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> parts = interval.Kind == AttentionKind.Machine
                ? Spans.Without((interval.Start, interval.End), waitsByCard[interval.Workstream]
                    .Where(wait => wait.Session is null || interval.Session is null
                                   || string.Equals(wait.Session, interval.Session, StringComparison.OrdinalIgnoreCase))
                    .Select(wait => (wait.From, wait.To)))
                : [(interval.Start, interval.End)];
            TimeFact template = Template(interval, byKey, memberOf);
            IReadOnlyList<IssueSpan> timeline = timelines.GetValueOrDefault(interval.Workstream) ?? [];
            TimeSpan? offset = AttentionOffset.Parse(interval.Offset);

            foreach ((DateTimeOffset start, DateTimeOffset end) in parts)
            {
                foreach ((DateTimeOffset from, DateTimeOffset to, DateOnly day) in SplitAtMidnight(start, end, offset, zone))
                {
                    foreach ((DateTimeOffset pieceStart, DateTimeOffset pieceEnd, string? issue) in SplitByIssue(from, to, timeline))
                    {
                        facts.Add(template with { Start = pieceStart, End = pieceEnd, Day = day, Issue = issue });
                    }
                }
            }
        }

        return facts;
    }

    private static TimeFact Template(
        AttentionInterval interval, Dictionary<string, Workstream> byKey, Func<string, ProjectMember?> memberOf)
    {
        string key = interval.Workstream;
        Workstream? card = byKey.GetValueOrDefault(key);
        bool stamped = interval.Offset is not null || interval.Project is not null;
        ProjectMember? member = card is null ? null : memberOf(key);
        string? viewProject = key.StartsWith(ProjectPrefix, StringComparison.OrdinalIgnoreCase) ? key[ProjectPrefix.Length..] : null;
        string? project = stamped
            ? interval.Project ?? viewProject
            : viewProject ?? card?.Project ?? member?.Project;
        string? pieceId = stamped ? interval.PieceId : member?.PieceId;

        return new TimeFact(interval.Kind, interval.Start, interval.End, default, key, TitleOf(key, card), project, null)
        {
            Area = card?.Area,
            Role = card?.Role ?? WorkstreamRole.None,
            PieceId = pieceId,
            WorkItem = pieceId is null ? null : member?.PieceId == pieceId ? member.Slug : card?.Slug ?? pieceId,
            Stage = interval.Stage,
            Session = interval.Session,
            Attribution = stamped ? TimeAttribution.Recorded : TimeAttribution.Inferred,
            Source = interval.Source,
        };
    }

    private static string TitleOf(string key, Workstream? card)
    {
        if (card is not null)
        {
            return card.Title;
        }

        if (key.StartsWith(ProjectPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return $"Project view ({key[ProjectPrefix.Length..]})";
        }

        return key.StartsWith(UnmatchedPrefix, StringComparison.OrdinalIgnoreCase)
            ? $"unmatched ({key[UnmatchedPrefix.Length..]})"
            : key;
    }

    // A line with a stamped offset keeps it for its whole length; an old line takes the zone's offset at each moment.
    private static IEnumerable<(DateTimeOffset From, DateTimeOffset To, DateOnly Day)> SplitAtMidnight(
        DateTimeOffset start, DateTimeOffset end, TimeSpan? stamped, TimeZoneInfo zone)
    {
        DateTimeOffset cursor = start;

        while (cursor < end)
        {
            TimeSpan offset = stamped ?? zone.GetUtcOffset(cursor.UtcDateTime);
            DateTimeOffset local = cursor.ToOffset(offset);
            DateTimeOffset midnight = new DateTimeOffset(local.Date.AddDays(1), offset);
            DateTimeOffset to = midnight < end ? midnight : end;

            yield return (cursor, to, DateOnly.FromDateTime(local.DateTime));

            cursor = to;
        }
    }

    private static IEnumerable<(DateTimeOffset From, DateTimeOffset To, string? Issue)> SplitByIssue(
        DateTimeOffset from, DateTimeOffset to, IReadOnlyList<IssueSpan> timeline)
    {
        DateTimeOffset cursor = from;

        foreach (IssueSpan? span in timeline.Where(span => span.End > from && span.Start < to))
        {
            DateTimeOffset spanStart = span.Start > cursor ? span.Start : cursor;
            DateTimeOffset spanEnd = span.End < to ? span.End : to;

            if (spanStart > cursor)
            {
                yield return (cursor, spanStart, null);
            }

            if (spanEnd > spanStart)
            {
                yield return (spanStart, spanEnd, span.Issue);
                cursor = spanEnd;
            }
        }

        if (to > cursor)
        {
            yield return (cursor, to, null);
        }
    }
}
