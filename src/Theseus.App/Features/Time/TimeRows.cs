using System.Globalization;
using System.Windows.Input;
using Theseus.Core.AgentTime;

namespace Theseus.App.Features.Time;

/// <summary>The chip on a card. A record, so unchanged figures leave the card untouched.</summary>
internal sealed record TimeBadge(string Text, string ToolTip, bool IsOver, bool IsMeasuring)
{
    /// <summary>Null when the card has nothing to show: no agent time, no estimate, nothing being measured.</summary>
    public static TimeBadge? From(CardTimeFigures figures)
    {
        ArgumentNullException.ThrowIfNull(figures);

        if (figures.Measuring)
        {
            return new TimeBadge("measuring", $"Agent time is being measured from this card's transcripts. {figures.Progress}", false, true);
        }

        if (figures.AgentTotalSeconds < 1 && figures.EstimateSeconds is null)
        {
            return null;
        }

        string today = TimeArithmetic.Text(figures.AgentTodaySeconds);
        string total = TimeArithmetic.Text(figures.AgentTotalSeconds);
        string gap = figures.ContainsLongGap ? " (gap)" : string.Empty;
        string text = figures.EstimateSeconds is { } estimate
            ? $"{today} today, {total} / {TimeArithmetic.Text(estimate)}{gap}"
            : $"{today} today, {total}{gap}";

        return new TimeBadge(text, TimeWords.Summary(figures), figures.OverEstimate, false);
    }
}

/// <summary>One session or sub-agent of the card on show.</summary>
internal sealed record TimeSourceRow(string Title, string Time, string Counted, string Why, bool IsSubAgent)
{
    public static TimeSourceRow From(SourceFigure figure, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(figure);

        MeasuredSource source = figure.Source;
        string gap = source.ContainsLongGap ? ", contains a long gap" : string.Empty;
        string time = TimeArithmetic.Text(figure.Seconds) + (source.Running ? ", running" : string.Empty) + gap;

        if (!source.IsSubAgent)
        {
            return new TimeSourceRow($"Session {TimeWords.Short(source.SessionId)}", time, "counted", TimeWords.Range(source, zone), false);
        }

        string group = source.Group.Length > 0 ? $" in {source.Group}" : string.Empty;
        string title = $"Sub-agent {source.AgentType ?? "of unknown type"}{group}: {source.Description ?? source.AgentId}";

        return new TimeSourceRow(title, time, source.Counted ? "counted in addition" : "not counted separately", source.Why, true);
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
internal sealed record TimeDayRow(string Day, string Ticket, string Agent, string Attended, string Detail)
{
    public static TimeDayRow From(TicketDay cell)
    {
        ArgumentNullException.ThrowIfNull(cell);

        int sessions = cell.Shares.Count(share => !share.Source.IsSubAgent);
        int counted = cell.Shares.Count(share => share.Source.IsSubAgent && share.Source.Counted);
        int notCounted = cell.Shares.Count(share => share.Source.IsSubAgent && !share.Source.Counted);
        string gap = cell.Shares.Any(share => share.Source.Counted && share.Source.ContainsLongGap) ? ", contains a long gap" : string.Empty;

        return new TimeDayRow(cell.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), cell.Ticket ?? "no ticket",
            TimeArithmetic.Text(cell.AgentSeconds), TimeArithmetic.Text(cell.AttendedSeconds),
            $"{sessions} session(s), {counted} sub-agent(s) counted, {notCounted} not counted{gap}");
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
        + (figures.ContainsLongGap ? " The agent figure contains a long gap, counted only up to the limit." : string.Empty);
}
