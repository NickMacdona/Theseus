using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.StandIn;

internal sealed record ToolServerReply(JsonNode? Result, string? Error);

/// <summary>Calls a tool on an HTTP server named by --mcp-config, as a session's MCP client would.</summary>
internal sealed class ToolServerClient
{
    private const string ProtocolVersion = "2025-06-18";

    private readonly Dictionary<string, string> _servers = new(StringComparer.Ordinal);

    public ToolServerClient(IEnumerable<string> configs)
    {
        foreach (string config in configs)
        {
            string json = config.TrimStart().StartsWith('{')
                ? config
                : File.Exists(config)
                    ? File.ReadAllText(config)
                    : throw new CommandLineException($"error: --mcp-config names '{config}', which is neither JSON nor an existing file.");

            JsonObject? root;
            try
            {
                root = JsonNode.Parse(json) as JsonObject;
            }
            catch (JsonException exception)
            {
                throw new CommandLineException($"error: an --mcp-config value is not valid JSON: {exception.Message}");
            }

            if (root?["mcpServers"] is not JsonObject servers)
            {
                throw new CommandLineException("error: an --mcp-config value has no mcpServers object.");
            }

            foreach (KeyValuePair<string, JsonNode?> server in servers)
            {
                if (server.Value?["type"]?.GetValue<string>() == "http" && server.Value["url"]?.GetValue<string>() is { } url)
                {
                    _servers[server.Key] = url;
                }
            }
        }
    }

    public IReadOnlyCollection<string> HttpServers => _servers.Keys;

    public string Resolve(string? server)
    {
        if (server is null)
        {
            return _servers.Keys.FirstOrDefault()
                ?? throw new ScenarioException("The scenario calls a tool server, but --mcp-config names no HTTP server.");
        }

        return _servers.ContainsKey(server)
            ? server
            : throw new ScenarioException($"The scenario calls tool server '{server}', which --mcp-config does not name.");
    }

    public ToolServerReply Call(string server, string tool, JsonObject arguments, TimeSpan timeout)
    {
        string url = _servers[server];
        using HttpClient client = new() { Timeout = timeout };
        string? sessionHeader = null;

        try
        {
            (JsonNode? initialised, sessionHeader) = Post(client, url, sessionHeader, new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = "initialize",
                ["params"] = new JsonObject
                {
                    ["protocolVersion"] = ProtocolVersion,
                    ["capabilities"] = new JsonObject(),
                    ["clientInfo"] = new JsonObject { ["name"] = "theseus-standin", ["version"] = Program.Version },
                },
            });

            if (initialised?["error"] is { } initialiseError)
            {
                return new ToolServerReply(null, initialiseError.ToJsonString(Jsonl.Compact));
            }

            Post(client, url, sessionHeader, new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });

            (JsonNode? reply, _) = Post(client, url, sessionHeader, new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 2,
                ["method"] = "tools/call",
                ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments.DeepClone() },
            });

            return reply?["error"] is { } error
                ? new ToolServerReply(null, error.ToJsonString(Jsonl.Compact))
                : new ToolServerReply(reply?["result"]?.DeepClone(), null);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new ToolServerReply(null, exception.Message);
        }
    }

    private static (JsonNode? Body, string? SessionHeader) Post(HttpClient client, string url, string? sessionHeader, JsonObject body)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(Jsonl.Compact), Encoding.UTF8, "application/json"),
        };

        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (sessionHeader is not null)
        {
            request.Headers.Add("Mcp-Session-Id", sessionHeader);
        }

        using HttpResponseMessage response = client.Send(request);
        string? returnedSession = response.Headers.TryGetValues("Mcp-Session-Id", out IEnumerable<string>? values)
            ? values.FirstOrDefault()
            : sessionHeader;

        using StreamReader reader = new(response.Content.ReadAsStream(), Encoding.UTF8);
        string text = reader.ReadToEnd();

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"The tool server answered {(int)response.StatusCode}: {text}");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, returnedSession);
        }

        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            text = string.Join("\n", text.Split('\n')
                .Where(line => line.StartsWith("data:", StringComparison.Ordinal))
                .Select(line => line["data:".Length..].Trim()));
        }

        return (JsonNode.Parse(text), returnedSession);
    }
}
