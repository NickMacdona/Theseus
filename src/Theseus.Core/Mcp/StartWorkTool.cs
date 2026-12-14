using System.Text.Json.Nodes;
using Theseus.Core.Attention;
using Theseus.Core.Refresh;

namespace Theseus.Core.Mcp;

public sealed class StartWorkTool : IMcpTool
{
    public const string ToolName = "start_work";

    public const string AddedToCard = "addedToCard";

    private readonly WorkLog _work;
    private readonly ICardIssues _issues;
    private readonly IRefreshRequests _refresh;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeZoneInfo _zone;

    public StartWorkTool(WorkLog work, ICardIssues issues, IRefreshRequests refresh, Func<DateTimeOffset> clock, TimeZoneInfo zone)
    {
        _work = work;
        _issues = issues;
        _refresh = refresh;
        _clock = clock;
        _zone = zone;
    }

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "Say that this session is now working on an issue, named by its issue key. Theseus measures the time from here; never send a duration. Call again for a different issue. "
        + "The issue is also shown on this session's card on the board.",
        new JsonObject
        {
            ["issue"] = McpToolContent.Property(WorkIssue.KeyDescription),
            ["summary"] = McpToolContent.Property("One line on what you are doing."),
        },
        "issue");

    /// <inheritdoc />
    public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        if (WorkIssue.In(arguments) is not { } issue)
        {
            return McpToolContent.Result(WorkIssue.Refusal, isError: true);
        }

        // The card before the mark: a failure leaves neither, so calling again starts clean.
        bool added = await _issues.AddAsync(session.WorkstreamKey, issue, cancellationToken).ConfigureAwait(false);

        if (added)
        {
            _refresh.Request($"{issue} was added to {session.WorkstreamKey}");
        }

        DateTimeOffset now = _clock();

        _work.Append(new WorkMark(session.SessionId, session.WorkstreamKey, WorkMarkKind.Start, issue,
            McpToolContent.Text(arguments["summary"])?.Trim(), now));

        JsonObject result = McpToolContent.Result(
            $"{session.WorkstreamTitle} is working on {issue} from {TimeZoneInfo.ConvertTime(now, _zone):HH:mm}. Theseus measures the time. "
            + (added ? $"{issue} is now shown on the card. " : string.Empty)
            + "Call start_work again for a different issue, or stop_work when you stop.");

        result[AddedToCard] = added;

        return result;
    }
}
