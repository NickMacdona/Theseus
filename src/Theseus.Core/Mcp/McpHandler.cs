using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Mcp;

/// <summary>
/// The session server's protocol: MCP over JSON-RPC, as the Streamable HTTP transport carries it,
/// answering every request with a single JSON object and no event stream.
///
/// The single surface for tools: <c>tools/list</c> and <c>tools/call</c> are answered from the
/// <see cref="IMcpTool"/> list given here and nothing else. A new tool is a new class registered
/// through the feature registry, never a branch in this file.
/// </summary>
public sealed class McpHandler
{
    /// <summary>The protocol versions understood, newest first.</summary>
    public static readonly IReadOnlyList<string> SupportedVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    /// <summary>What sessions are told about the server when they connect.</summary>
    public const string Instructions =
        "Theseus launched this session and measures its time; you only say what you are working on. "
        + "When you begin work on an issue, call start_work with its issue key. Call start_work again when you "
        + "move to a different issue, and stop_work when you stop working on issues. Never estimate, report or "
        + "log a duration of your own. When asked to log time against an issue, call time_for for the issue: it returns "
        + "attended time (the user at this work's tab) and machine time (sessions working) separately. Show the "
        + "user both, let them choose which to log, and get their approval before writing any worklog.";

    private readonly IReadOnlyList<IMcpTool> _tools;
    private readonly Dictionary<string, IMcpTool> _byName = new(StringComparer.Ordinal);
    private readonly Func<string, McpSession?> _sessions;

    /// <param name="sessions">Finds the session a request's path names, or null for one Theseus did not launch.</param>
    /// <exception cref="ArgumentException">Two tools share a name, or one has none.</exception>
    public McpHandler(IReadOnlyList<IMcpTool> tools, Func<string, McpSession?> sessions)
    {
        ArgumentNullException.ThrowIfNull(tools);

        foreach (IMcpTool tool in tools)
        {
            if (string.IsNullOrWhiteSpace(tool.Name))
            {
                throw new ArgumentException($"The tool {tool.GetType().FullName} has no name.", nameof(tools));
            }

            if (!_byName.TryAdd(tool.Name, tool))
            {
                throw new ArgumentException(
                    $"Two tools are named '{tool.Name}': {_byName[tool.Name].GetType().FullName} and {tool.GetType().FullName}. Tool names must be unique.",
                    nameof(tools));
            }
        }

        _tools = tools;
        _sessions = sessions;
    }

    /// <summary>The name of every tool offered, in registration order.</summary>
    public IReadOnlyList<string> ToolNames => [.. _tools.Select(tool => tool.Name)];

    /// <summary>Answers one POSTed JSON-RPC message for the session its path names.</summary>
    public async Task<McpResponse> HandleAsync(
        string sessionId, string body, string? protocolVersionHeader, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(protocolVersionHeader) && !SupportedVersions.Contains(protocolVersionHeader.Trim()))
        {
            return new McpResponse(400, Error(null, -32600, $"Unsupported MCP-Protocol-Version: {protocolVersionHeader}"));
        }

        JsonNode? message;

        try
        {
            message = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return new McpResponse(400, Error(null, -32700, "Parse error"));
        }

        if (message is not JsonObject request)
        {
            return new McpResponse(400, Error(null, -32600, "Expected a single JSON-RPC message"));
        }

        string? method = McpToolContent.Text(request["method"]);

        if (method is null || request["id"] is not { } requestId)
        {
            return new McpResponse(202, null);
        }

        JsonNode id = requestId.DeepClone();

        return method switch
        {
            "initialize" => Ok(id, Initialize(request["params"] as JsonObject)),
            "ping" => Ok(id, new JsonObject()),
            "tools/list" => Ok(id, ToolsList()),
            "tools/call" => await CallToolAsync(id, sessionId, request["params"] as JsonObject, cancellationToken)
                .ConfigureAwait(false),
            _ => new McpResponse(200, Error(id, -32601, $"Method not found: {method}")),
        };
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        string? requested = McpToolContent.Text(parameters?["protocolVersion"]);

        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && SupportedVersions.Contains(requested) ? requested : SupportedVersions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = TheseusMcp.ServerName, ["title"] = "Theseus", ["version"] = "1.0.0" },
            ["instructions"] = Instructions,
        };
    }

    private JsonObject ToolsList() => new()
    {
        ["tools"] = new JsonArray([.. _tools.Select(tool => (JsonNode?)tool.Descriptor.DeepClone())]),
    };

    private async Task<McpResponse> CallToolAsync(
        JsonNode id, string sessionId, JsonObject? parameters, CancellationToken cancellationToken)
    {
        string? name = McpToolContent.Text(parameters?["name"]);

        if (name is null || !_byName.TryGetValue(name, out IMcpTool? tool))
        {
            return new McpResponse(200, Error(id, -32602, $"Unknown tool: {name}"));
        }

        JsonObject arguments = parameters?["arguments"] as JsonObject ?? new JsonObject();

        if (_sessions(sessionId) is not { } session)
        {
            return Ok(id, McpToolContent.Result(
                $"Session {sessionId} was not launched by Theseus, so it has no workstream to record time against.",
                isError: true));
        }

        try
        {
            return Ok(id, await tool.CallAsync(session, arguments, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The session is owed an answer it can read; the fault itself goes to the log, which is
            // where whoever owns the tool will look.
            TheseusLog.Error(exception, "The tool {Tool} failed for session {SessionId}", name, sessionId);

            return Ok(id, McpToolContent.Result($"{name} failed: {exception.Message}", isError: true));
        }
    }

    private static McpResponse Ok(JsonNode id, JsonObject result) =>
        new(200, new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString());

    private static string Error(JsonNode? id, int code, string message) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        }.ToJsonString();
}
