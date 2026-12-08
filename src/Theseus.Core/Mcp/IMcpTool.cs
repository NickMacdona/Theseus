using System.Text.Json.Nodes;

namespace Theseus.Core.Mcp;

/// <summary>
/// One tool the session server offers. Registered through the feature registry; the server lists
/// it, routes calls to it by name, and approves it for launched sessions without anything else changing.
/// </summary>
public interface IMcpTool
{
    /// <summary>The name sessions call it by. Unique across the server.</summary>
    string Name { get; }

    /// <summary>The <c>tools/list</c> entry: name, description and input schema. See <see cref="McpToolContent.Descriptor"/>.</summary>
    JsonObject Descriptor { get; }

    /// <summary>
    /// Runs the tool for the session the request's path named. Returns a tool result
    /// (<see cref="McpToolContent.Result"/>); a refusal the session can act on is a result with
    /// <c>isError</c>, not an exception.
    /// </summary>
    Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken);
}
