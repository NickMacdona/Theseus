using System.Globalization;
using System.Windows.Input;
using Theseus.Core.AgentTime;

namespace Theseus.App.Features.Time;

/// <summary>The chip on a card. A record, so unchanged figures leave the card untouched.</summary>
/// <param name="HasSilences">Some silence over the limit was excluded: a problem to look into, not time.</param>
internal sealed record TimeBadge(string Text, string ToolTip, bool IsOver, bool IsMeasuring, bool HasSilences)
{
    /// <summary>Null when the card has nothing to show: no agent time, no estimate, nothing being measured.</summary>
    public static TimeBadge? From(CardTimeFigures figures)
    {
        ArgumentNullException.ThrowIfNull(figures);

        if (figures.Measuring)
        {
            return new TimeBadge("measuring", $"Agent time is being measured from this card's transcripts. {figures.Progress}", false, true, false);
        }

        bool hasSilences = figures.Silences.Count > 0;

        if (figures.AgentTotalSeconds < 1 && figures.EstimateSeconds is null && !hasSilences)
        {
            return null;
        }

        string today = TimeArithmetic.Text(figures.AgentTodaySeconds);
        string total = TimeArithmetic.Text(figures.AgentTotalSeconds);
        string silences = hasSilences
            ? $" | ! {TimeWords.Count(figures.Silences.Count, "silence")} {TimeArithmetic.Text(figures.ExcludedTotalSeconds)}"
            : string.Empty;
        string text = figures.EstimateSeconds is { } estimate
            ? $"{today} today, {total} / {TimeArithmetic.Text(estimate)}{silences}"
            : $"{today} today, {total}{silences}";

        return new TimeBadge(text, TimeWords.Summary(figures), figures.OverEstimate, false, hasSilences);
    }
}

/// <summary>One session or sub-agent of the card on show.</summary>
internal sealed record TimeSourceRow(string Title, string Time, string Counted, string Why, bool IsSubAgent)
{
    public static TimeSourceRow From(SourceFigure figure, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(figure);

        MeasuredSource source = figure.Source;
        string silences = figure.Excluded.Count > 0
            ? $", {TimeWords.Count(figure.Excluded.Count, "silence")} excluded: {TimeArithmetic.Text(figure.ExcludedSeconds)}"
            : string.Empty;
        string time = TimeArithmetic.Text(figure.Seconds) + (source.Running ? ", running" : string.Empty) + silences;

        return new TimeSourceRow(TimeWords.Title(source), time,
            source.IsSubAgent ? (source.Counted ? "counted in addition" : "not counted separately") : "counted",
            source.IsSubAgent ? source.Why : TimeWords.Range(source, zone), source.IsSubAgent);
    }
}

/// <summary>One excluded silence of the card on show: whose, when it began, and how long it was awake.</summary>
internal sealed record TimeSilenceRow(string Text)
{
    public static TimeSilenceRow From(ExcludedSilence silence, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(silence);

        string slept = silence.Seconds < silence.Span.Seconds
            ? $" ({TimeArithmetic.Text(silence.Span.Seconds)} on the clock, the rest asleep)"
            : string.Empty;

        return new TimeSilenceRow(
            $"{TimeWords.Title(silence.Source)}: from {TimeWords.Local(silence.Span.Start, zone)}, {TimeArithmetic.Text(silence.Seconds)}{slept}");
    }
}

internal sealed record TimeTicketRow(string Text)
{
    public static TimeTicketRow From(TicketChange change, bool first, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(change);

        string ticket = change.Ticket ?? "no ticket";
        string who = change.SetByOwner ? "set by you" : "the card's first issue key";

        return new TimeTicketRow(first
            ? $"{ticket} for everything until the next change ({who})"
            : $"{ticket} from {TimeWords.Local(change.AtUtc, zone)} ({who})");
    }
}

/// <summary>One ticket on one local day, in the side panel.</summary>
/// <param name="Excluded">The silences over the limit excluded on that day, with their awake time; "none" without any.</param>
internal sealed record TimeDayRow(string Day, string Ticket, string Agent, string Attended, string Excluded, string Detail)
{
    public static TimeDayRow From(TicketDay cell)
    {
        ArgumentNullException.ThrowIfNull(cell);

        int sessions = cell.Shares.Count(share => !share.Source.IsSubAgent);
        int counted = cell.Shares.Count(share => share.Source.IsSubAgent && share.Source.Counted);
        int notCounted = cell.Shares.Count(share => share.Source.IsSubAgent && !share.Source.Counted);
        string excluded = cell.ExcludedSilences > 0
            ? $"{TimeWords.Count(cell.ExcludedSilences, "silence")} {TimeArithmetic.Text(cell.ExcludedSeconds)}"
            : "none";

        return new TimeDayRow(cell.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), cell.Ticket ?? "no ticket",
            TimeArithmetic.Text(cell.AgentSeconds), TimeArithmetic.Text(cell.AttendedSeconds), excluded,
            $"{sessions} session(s), {counted} sub-agent(s) counted, {notCounted} not counted");
    }
}

/// <summary>One past export, in the side panel.</summary>
internal sealed record TimeExportRow(string Id, string Heading, string Path, string State, bool CanPost, ICommand PostCommand)
{
    public static TimeExportRow From(ExportRecord record, bool postingAvailable, TimeZoneInfo zone, ICommand postCommand)
    {
        ArgumentNullException.ThrowIfNull(record);

        string corrections = record.Corrections > 0 ? $", {record.Corrections} correction(s) reported" : string.Empty;
        string heading =
            $"{TimeWords.Local(record.CreatedUtc, zone)}: {record.From:yyyy-MM-dd} to {record.To:yyyy-MM-dd}, {record.Entries} entr{(record.Entries == 1 ? "y" : "ies")}, {TimeArithmetic.Text(record.AgentSeconds)} of agent time{corrections}";
        string state = record.Posted is { } posted
            ? $"Posted {TimeWords.Local(posted.AtUtc, zone)}. {posted.Message}{(posted.Url is { } url ? $" {url}" : string.Empty)}"
            : record.LastPostOutcome ?? "Not posted.";

        return new TimeExportRow(record.Id, heading, record.File, state,
            postingAvailable && record.Posted is null && record.Entries > 0, postCommand);
    }
}

internal static class TimeWords
{
    public static string Short(string sessionId) => sessionId.Length <= 8 ? sessionId : sessionId[..8];

    public static string Count(int count, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");

    public static string Title(MeasuredSource source)
    {
        if (!source.IsSubAgent)
        {
            return $"Session {Short(source.SessionId)}";
        }

        string group = source.Group.Length > 0 ? $" in {source.Group}" : string.Empty;

        return $"Sub-agent {source.AgentType ?? "of unknown type"}{group}: {source.Description ?? source.AgentId}";
    }

    /// <summary>Empty when nothing was excluded.</summary>
    public static string Silences(CardTimeFigures figures) =>
        figures.Silences.Count == 0
            ? string.Empty
            : $"{Count(figures.Silences.Count, "silence")} over {TimeArithmetic.Text(figures.SilenceLimit.TotalSeconds)} excluded: {TimeArithmetic.Text(figures.ExcludedTotalSeconds)}";

    public static string Local(DateTimeOffset at, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string Range(MeasuredSource source, TimeZoneInfo zone) =>
        source.FirstUtc is { } first && source.LastUtc is { } last
            ? $"{Local(first, zone)} to {Local(last, zone)}"
            : "no turns yet";

    public static string Agent(CardTimeFigures figures) =>
        $"Agent time: {TimeArithmetic.Text(figures.AgentTodaySeconds)} today, {TimeArithmetic.Text(figures.AgentTotalSeconds)} in total";

    public static string Attended(CardTimeFigures figures) =>
        $"Attended time: {TimeArithmetic.Text(figures.AttendedTodaySeconds)} today, {TimeArithmetic.Text(figures.AttendedTotalSeconds)} in total";

    public static string Difference(CardTimeFigures figures)
    {
        if (figures.EstimateSeconds is not { } estimate || figures.RemainingSeconds is not { } remaining)
        {
            return "No estimate.";
        }

        return remaining < 0
            ? $"Estimate {TimeArithmetic.Text(estimate)}: {TimeArithmetic.Text(remaining)} over."
            : $"Estimate {TimeArithmetic.Text(estimate)}: {TimeArithmetic.Text(remaining)} left.";
    }

    public static string Summary(CardTimeFigures figures) =>
        $"{Agent(figures)}. {Difference(figures)} {Attended(figures)}."
        + (figures.Silences.Count > 0 ? $" {Silences(figures)}; none of it is counted." : string.Empty);
}
