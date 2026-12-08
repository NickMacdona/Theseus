using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

/// <summary>
/// The time spent on an issue. A session never sends a duration: the time comes from the attention
/// sampler, attended and machine separately, and the person logging decides which to use.
/// </summary>
public sealed class TimeForTool : IMcpTool
{
    public const string ToolName = "time_for";

    private readonly WorkLog _work;
    private readonly Func<IReadOnlyList<AttentionInterval>> _attention;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeZoneInfo _zone;

    /// <param name="zone">The time zone a bare date means midnight in.</param>
    public TimeForTool(
        WorkLog work,
        Func<IReadOnlyList<AttentionInterval>> attention,
        Func<DateTimeOffset> clock,
        TimeZoneInfo zone)
    {
        _work = work;
        _attention = attention;
        _clock = clock;
        _zone = zone;
    }

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "The time spent on an issue, named by its issue key, as attended time and machine time, never added together. Use when logging time: show the user both and let them choose.",
        new JsonObject
        {
            ["issue"] = McpToolContent.Property(WorkIssue.KeyDescription),
            ["from"] = McpToolContent.Property("Start, as an ISO 8601 date or date-time. A date means midnight. Defaults to the start of today."),
            ["to"] = McpToolContent.Property("End, as an ISO 8601 date or date-time. Defaults to now."),
        },
        "issue");

    /// <inheritdoc />
    public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        if (WorkIssue.In(arguments) is not { } issue)
        {
            return Task.FromResult(McpToolContent.Result(WorkIssue.Refusal, isError: true));
        }

        DateTimeOffset now = _clock();

        if (!TryWhen(McpToolContent.Text(arguments["from"]), StartOfDay(now), out DateTimeOffset from)
            || !TryWhen(McpToolContent.Text(arguments["to"]), now, out DateTimeOffset to))
        {
            return Task.FromResult(McpToolContent.Result(
                "from and to must be ISO 8601 dates or date-times, for example 2026-09-17.", isError: true));
        }

        if (to <= from)
        {
            return Task.FromResult(McpToolContent.Result("to must be later than from.", isError: true));
        }

        IssueTime time = IssueTimeCalculator.For(issue, _work.Read(), _attention(), from, to, now);

        JsonObject report = new()
        {
            ["issue"] = issue,
            ["from"] = Local(from).ToString("o", CultureInfo.InvariantCulture),
            ["to"] = Local(to).ToString("o", CultureInfo.InvariantCulture),
            ["attendedMinutes"] = Minutes(time.Attended),
            ["attended"] = Say(time.Attended),
            ["machineMinutes"] = Minutes(time.Machine),
            ["machine"] = Say(time.Machine),
            ["workstreams"] = new JsonArray([.. time.Workstreams.Select(workstream => (JsonNode?)workstream)]),
            ["note"] = "Attended is time the user spent at this work's tab; machine is time sessions spent working on it. "
                       + "They are never added together. Ask the user which to log, and get their approval before writing a worklog.",
        };

        return Task.FromResult(McpToolContent.Result(
            report.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
    }

    private bool TryWhen(string? text, DateTimeOffset fallback, out DateTimeOffset when)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            when = fallback;
            return true;
        }

        if (DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        {
            DateTime midnight = date.ToDateTime(TimeOnly.MinValue);
            when = new DateTimeOffset(midnight, _zone.GetUtcOffset(midnight));
            return true;
        }

        return DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out when);
    }

    private DateTimeOffset StartOfDay(DateTimeOffset now)
    {
        DateTime midnight = Local(now).Date;

        return new DateTimeOffset(midnight, _zone.GetUtcOffset(midnight));
    }

    private DateTimeOffset Local(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, _zone);

    private static int Minutes(TimeSpan span) => (int)Math.Round(span.TotalMinutes);

    private static string Say(TimeSpan span) =>
        $"{(int)span.TotalHours}h{span.Minutes.ToString("00", CultureInfo.InvariantCulture)}";
}
