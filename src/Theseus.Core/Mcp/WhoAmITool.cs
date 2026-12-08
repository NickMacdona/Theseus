using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

public sealed class WhoAmITool : IMcpTool
{
    public const string ToolName = "whoami";

    private readonly WorkLog _work;

    public WhoAmITool(WorkLog work) => _work = work;

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "Which workstream this session is, and the issue it is currently working on.",
        new JsonObject());

    /// <inheritdoc />
    public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken) =>
        Task.FromResult(McpToolContent.Result(new JsonObject
        {
            ["sessionId"] = session.SessionId,
            ["workstream"] = session.WorkstreamKey,
            ["title"] = session.WorkstreamTitle,
            ["workingOn"] = WorkIssue.Current(_work, session.SessionId),
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
}
