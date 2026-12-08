using System.Text.Json.Nodes;
using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

public sealed class StopWorkTool : IMcpTool
{
    public const string ToolName = "stop_work";

    private readonly WorkLog _work;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeZoneInfo _zone;

    public StopWorkTool(WorkLog work, Func<DateTimeOffset> clock, TimeZoneInfo zone)
    {
        _work = work;
        _clock = clock;
        _zone = zone;
    }

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "Say that this session has stopped working on issues.",
        new JsonObject());

    /// <inheritdoc />
    public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        if (WorkIssue.Current(_work, session.SessionId) is not { } issue)
        {
            return Task.FromResult(
                McpToolContent.Result("This session is not working on an issue, so there was nothing to stop."));
        }

        DateTimeOffset now = _clock();

        _work.Append(new WorkMark(session.SessionId, session.WorkstreamKey, WorkMarkKind.Stop, null, null, now));

        return Task.FromResult(McpToolContent.Result(
            $"Stopped work on {issue} at {TimeZoneInfo.ConvertTime(now, _zone):HH:mm}."));
    }
}
