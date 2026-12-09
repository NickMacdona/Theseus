using System.Text;
using System.Text.Json;
using Theseus.Core.Transcripts;

namespace Theseus.Core.Lineage;

/// <summary>What lineage reads from a transcript line beyond what <see cref="TranscriptLine"/> already parsed.</summary>
public static class TranscriptReading
{
    private const string UsageMarker = "\"usage\"";
    private const string MetaMarker = "\"isMeta\":true";

    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 512 };

    private static readonly string[] UsageParts =
        ["input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens", "output_tokens"];

    /// <summary>A prompt the session took: a user line that is not a tool result, a note of the client's own, or a compaction summary.</summary>
    public static bool IsTurn(TranscriptLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.Type == "user"
               && !line.IsSidechain
               && !line.IsCompactSummary
               && line.ToolResults.Count == 0
               && !line.Text.Contains(MetaMarker, StringComparison.Ordinal);
    }

    /// <summary>
    /// The context an assistant line reports: everything it was sent plus what it wrote. Null when the
    /// line is not an assistant's or carries no usage.
    /// </summary>
    public static long? ContextTokens(TranscriptLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.Type != "assistant" || line.IsSidechain || !line.Text.Contains(UsageMarker, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(line.Text, DocumentOptions);

            if (!document.RootElement.TryGetProperty("message", out JsonElement message)
                || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("usage", out JsonElement usage)
                || usage.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            long total = 0;
            bool any = false;

            foreach (string part in UsageParts)
            {
                if (usage.TryGetProperty(part, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long tokens))
                {
                    total += tokens;
                    any = true;
                }
            }

            return any ? total : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The text of a compaction summary line: its message content, or the line as written when it has none.</summary>
    public static string SummaryText(TranscriptLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        try
        {
            using JsonDocument document = JsonDocument.Parse(line.Text, DocumentOptions);

            if (document.RootElement.TryGetProperty("message", out JsonElement message)
                && message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("content", out JsonElement content))
            {
                if (content.ValueKind == JsonValueKind.String)
                {
                    return content.GetString() ?? line.Text;
                }

                if (content.ValueKind == JsonValueKind.Array)
                {
                    StringBuilder text = new();

                    foreach (JsonElement block in content.EnumerateArray())
                    {
                        if (block.ValueKind == JsonValueKind.Object
                            && block.TryGetProperty("text", out JsonElement part)
                            && part.ValueKind == JsonValueKind.String)
                        {
                            text.AppendLine(part.GetString());
                        }
                    }

                    if (text.Length > 0)
                    {
                        return text.ToString().TrimEnd();
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return line.Text;
    }
}
