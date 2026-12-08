using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Theseus.Core.Transcripts;

/// <summary>
/// A parsed view of one transcript line. Every line type parses, including bookkeeping types this
/// code has never heard of: what is not recognised is left null or empty, and <see cref="Text"/>
/// always holds the line as written so an observer can search it without parsing it again.
/// </summary>
public sealed class TranscriptLine
{
    public const string CompactBoundarySubtype = "compact_boundary";

    public const string TurnDurationSubtype = "turn_duration";

    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 512 };

    private TranscriptLine(string text, long byteOffset)
    {
        Text = text;
        ByteOffset = byteOffset;
    }

    public string Text { get; }

    /// <summary>Where the line starts in its file.</summary>
    public long ByteOffset { get; }

    public string? Type { get; private init; }

    public string? Subtype { get; private init; }

    public DateTimeOffset? TimestampUtc { get; private init; }

    public string? Uuid { get; private init; }

    public string? ParentUuid { get; private init; }

    public string? SessionId { get; private init; }

    public string? Cwd { get; private init; }

    public string? GitBranch { get; private init; }

    public bool IsSidechain { get; private init; }

    public string? AgentId { get; private init; }

    public bool IsCompactBoundary => Type == "system" && Subtype == CompactBoundarySubtype;

    public CompactionMetadata? Compaction { get; private init; }

    public bool IsCompactSummary { get; private init; }

    public string? Model { get; private init; }

    public IReadOnlyList<ToolCall> ToolCalls { get; private init; } = [];

    public IReadOnlyList<ToolResult> ToolResults { get; private init; } = [];

    /// <summary>Set on a system line of subtype turn_duration only.</summary>
    public long? TurnDurationMs { get; private init; }

    /// <summary>Null when the line is not a JSON object; the caller reports it as malformed.</summary>
    public static TranscriptLine? TryParse(string line, long byteOffset = 0) =>
        TryParse(Encoding.UTF8.GetBytes(line), byteOffset);

    /// <inheritdoc cref="TryParse(string, long)"/>
    public static TranscriptLine? TryParse(ReadOnlyMemory<byte> utf8Line, long byteOffset)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8Line, DocumentOptions);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string text = Encoding.UTF8.GetString(utf8Line.Span);
            string? type = StringOf(root, "type");
            string? subtype = StringOf(root, "subtype");
            JsonElement message = PropertyOf(root, "message", JsonValueKind.Object);
            (IReadOnlyList<ToolCall> calls, IReadOnlyList<ToolResult> results) = Blocks(message);

            return new TranscriptLine(text, byteOffset)
            {
                Type = type,
                Subtype = subtype,
                TimestampUtc = ReadTimestamp(root),
                Uuid = StringOf(root, "uuid"),
                ParentUuid = StringOf(root, "parentUuid"),
                SessionId = StringOf(root, "sessionId"),
                Cwd = StringOf(root, "cwd"),
                GitBranch = StringOf(root, "gitBranch"),
                IsSidechain = BooleanOf(root, "isSidechain"),
                AgentId = StringOf(root, "agentId"),
                Compaction = type == "system" && subtype == CompactBoundarySubtype ? ReadCompaction(root) : null,
                IsCompactSummary = BooleanOf(root, "isCompactSummary"),
                Model = StringOf(message, "model"),
                ToolCalls = calls,
                ToolResults = results,
                TurnDurationMs = type == "system" && subtype == TurnDurationSubtype ? NumberOf(root, "durationMs") : null,
            };
        }
    }

    private static (IReadOnlyList<ToolCall> Calls, IReadOnlyList<ToolResult> Results) Blocks(JsonElement message)
    {
        JsonElement content = PropertyOf(message, "content", JsonValueKind.Array);
        if (content.ValueKind != JsonValueKind.Array)
        {
            return ([], []);
        }

        List<ToolCall>? calls = null;
        List<ToolResult>? results = null;
        foreach (JsonElement block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? blockType = StringOf(block, "type");
            if (blockType == "tool_use" && StringOf(block, "id") is { } id && StringOf(block, "name") is { } name)
            {
                JsonElement input = PropertyOf(block, "input", JsonValueKind.Object);
                string? filePath = StringOf(input, "file_path") ?? StringOf(input, "notebook_path");
                calls ??= [];
                calls.Add(new ToolCall(id, name, filePath, StringOf(input, "command")));
            }
            else if (blockType == "tool_result" && StringOf(block, "tool_use_id") is { } toolUseId)
            {
                results ??= [];
                results.Add(new ToolResult(toolUseId, BooleanOf(block, "is_error")));
            }
        }

        return (calls is null ? [] : calls, results is null ? [] : results);
    }

    private static CompactionMetadata? ReadCompaction(JsonElement root)
    {
        JsonElement metadata = PropertyOf(root, "compactMetadata", JsonValueKind.Object);

        return metadata.ValueKind == JsonValueKind.Object
            ? new CompactionMetadata(StringOf(metadata, "trigger"), NumberOf(metadata, "preTokens"), NumberOf(metadata, "postTokens"))
            : null;
    }

    private static DateTimeOffset? ReadTimestamp(JsonElement root) =>
        StringOf(root, "timestamp") is { } value
        && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsed)
            ? parsed.ToUniversalTime()
            : null;

    private static JsonElement PropertyOf(JsonElement element, string name, JsonValueKind kind) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == kind
            ? value
            : default;

    private static string? StringOf(JsonElement element, string name) =>
        PropertyOf(element, name, JsonValueKind.String) is { ValueKind: JsonValueKind.String } value
            ? value.GetString()
            : null;

    private static bool BooleanOf(JsonElement element, string name) =>
        PropertyOf(element, name, JsonValueKind.True).ValueKind == JsonValueKind.True;

    private static long? NumberOf(JsonElement element, string name) =>
        PropertyOf(element, name, JsonValueKind.Number) is { ValueKind: JsonValueKind.Number } value
        && value.TryGetDouble(out double number)
        && number is >= long.MinValue and <= long.MaxValue
            ? (long)number
            : null;
}
