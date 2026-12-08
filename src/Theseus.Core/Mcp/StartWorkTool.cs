using System.Text.Json.Nodes;
using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

public sealed class StartWorkTool : IMcpTool
{
    public const string ToolName = "start_work";

    private readonly WorkLog _work;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeZoneInfo _zone;

    public StartWorkTool(WorkLog work, Func<DateTimeOffset> clock, TimeZoneInfo zone)
    {
        _work = work;
        _clock = clock;
        _zone = zone;
    }

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "Say that this session is now working on an issue, named by its issue key. Theseus measures the time from here; never send a duration. Call again for a different issue.",
        new JsonObject
        {
            ["issue"] = McpToolContent.Property(WorkIssue.KeyDescription),
            ["summary"] = McpToolContent.Property("One line on what you are doing."),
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

        _work.Append(new WorkMark(session.SessionId, session.WorkstreamKey, WorkMarkKind.Start, issue,
            McpToolContent.Text(arguments["summary"])?.Trim(), now));

        return Task.FromResult(McpToolContent.Result(
            $"{session.WorkstreamTitle} is working on {issue} from {TimeZoneInfo.ConvertTime(now, _zone):HH:mm}. Theseus measures the time. "
            + "Call start_work again for a different issue, or stop_work when you stop."));
    }
}
