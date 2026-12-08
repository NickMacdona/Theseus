using System.Text.Json;

namespace Theseus.Core.Transcripts;

internal static class SubAgentMetaReader
{
    /// <summary>Null when the file is not a JSON object, which is how a meta file looks mid-write.</summary>
    public static async Task<SubAgentMeta?> ReadAsync(
        Func<string, Stream> openRead, string path, string agentId, CancellationToken cancellationToken)
    {
        await using Stream stream = openRead(path);
        try
        {
            using JsonDocument document = await JsonDocument.ParseAsync(stream, default, cancellationToken);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new SubAgentMeta(
                agentId,
                StringOf(root, "agentType"),
                StringOf(root, "description"),
                StringOf(root, "toolUseId"),
                root.TryGetProperty("finished", out JsonElement finished) && finished.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
