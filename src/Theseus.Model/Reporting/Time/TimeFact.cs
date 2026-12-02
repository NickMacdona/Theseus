using System.Globalization;
using Theseus.Model.Attention;
using Theseus.Model.Domain;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// One piece of measured time, the row shape every view of the Time window and every export is built from, so the screen
/// and the export cannot disagree (SUGGESTIONS.md section 2, accepted 2026-11-27). Split at local midnight, at a change
/// of Jira issue and, because 7.3 splits a line when its stamp changes, at a change of stage.
/// </summary>
/// <param name="Kind">Attended or machine. The two are never added together.</param>
/// <param name="Start">When it began.</param>
/// <param name="End">When it ended.</param>
/// <param name="Day">The local day, by the offset stamped on the line (decision 17).</param>
/// <param name="Card">The card's key, or the attention line's own name for time at a project's view or an unmatched tab.</param>
/// <param name="CardTitle">What the card is called.</param>
/// <param name="Project">The project, or null for ad hoc work.</param>
/// <param name="Issue">The Jira issue a session had started work on, or null.</param>
public sealed record TimeFact(
    AttentionKind Kind,
    DateTimeOffset Start,
    DateTimeOffset End,
    DateOnly Day,
    string Card,
    string CardTitle,
    string? Project,
    string? Issue)
{
    /// <summary>The board row the card sits in, or null.</summary>
    public string? Area { get; init; }

    /// <summary>The card's role: an ordinary card, the independent check, or the test-case writer.</summary>
    public WorkstreamRole Role { get; init; }

    /// <summary>The stable id of the work item the time belongs to, or null.</summary>
    public string? PieceId { get; init; }

    /// <summary>What the work item is called: its card's slug in the project, or its id when that is not known.</summary>
    public string? WorkItem { get; init; }

    /// <summary>The stage the card's session had last reported, or null.</summary>
    public string? Stage { get; init; }

    /// <summary>The session it was measured on, or null on lines from before 7.3.</summary>
    public string? Session { get; init; }

    /// <summary>Whether its project and work item were stamped when written, or inferred from today's board.</summary>
    public TimeAttribution Attribution { get; init; }

    /// <summary>Where it was seen: terminal, theseus, ledger, or null.</summary>
    public string? Source { get; init; }

    /// <summary>How long it lasted, in hours.</summary>
    public double Hours => (End - Start).TotalHours;

    /// <summary>Its ISO week, Monday first, as <c>2026-W48</c> (decision 17).</summary>
    public string Week => IsoWeekOf(Day);

    /// <summary>The ISO week of a day, as <c>2026-W48</c>.</summary>
    public static string IsoWeekOf(DateOnly day)
    {
        var date = day.ToDateTime(TimeOnly.MinValue);

        return string.Create(CultureInfo.InvariantCulture, $"{ISOWeek.GetYear(date)}-W{ISOWeek.GetWeekOfYear(date):00}");
    }
}
