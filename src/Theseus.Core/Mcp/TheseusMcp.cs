using System.Text.Json.Nodes;

namespace Theseus.Core.Mcp;

/// <summary>Where the session time server listens, and how a launched session is told to reach it.</summary>
public static class TheseusMcp
{
    /// <summary>The port it listens on, on localhost only.</summary>
    public const int DefaultPort = 47813;

    /// <summary>The name sessions see its tools under: <c>mcp__theseus__start_work</c>.</summary>
    public const string ServerName = "theseus";

    /// <summary>
    /// The <c>--allowedTools</c> value that lets a launched session use exactly these tools without
    /// being asked each time. Named one by one, never with a wildcard: a tool is approved because a
    /// module registered it, not because it happens to be reachable. It travels on the launch.
    /// </summary>
    public static string AllowedToolsFor(IEnumerable<string> toolNames) =>
        string.Join(",", toolNames.Select(tool => $"mcp__{ServerName}__{tool}"));

    /// <summary>
    /// The endpoint for one session. The session is identified by its path rather than by anything it
    /// says, so a session cannot record work against a workstream that is not its own.
    /// </summary>
    public static string UrlFor(int port, string sessionId) =>
        $"http://localhost:{port}/mcp/{Uri.EscapeDataString(sessionId)}";

    /// <summary>The <c>--mcp-config</c> value that points one session at the server.</summary>
    public static string ConfigJson(int port, string sessionId) =>
        new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                [ServerName] = new JsonObject
                {
                    ["type"] = "http",
                    ["url"] = UrlFor(port, sessionId),
                },
            },
        }.ToJsonString();
}
