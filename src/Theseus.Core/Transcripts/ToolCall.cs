namespace Theseus.Core.Transcripts;

/// <summary>
/// A tool_use block. <see cref="FilePath"/> is the input's file_path or notebook_path, and
/// <see cref="Command"/> its command, when the tool takes one.
/// </summary>
public sealed record ToolCall(string Id, string Name, string? FilePath, string? Command);
