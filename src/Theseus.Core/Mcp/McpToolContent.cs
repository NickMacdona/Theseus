using System.Text.Json.Nodes;

namespace Theseus.Core.Mcp;

/// <summary>The JSON shapes every tool shares: its descriptor, its string properties and its result.</summary>
public static class McpToolContent
{
    public static JsonObject Descriptor(string name, string description, JsonObject properties, params string[] required)
    {
        JsonObject schema = new() { ["type"] = "object", ["properties"] = properties };

        if (required.Length > 0)
        {
            schema["required"] = new JsonArray([.. required.Select(field => (JsonNode?)field)]);
        }

        return new JsonObject { ["name"] = name, ["description"] = description, ["inputSchema"] = schema };
    }

    public static JsonObject Property(string description) =>
        new() { ["type"] = "string", ["description"] = description };

    public static JsonObject Result(string text, bool isError = false) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    public static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
