using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.Model.Primitives;

/// <summary>
/// Claude Code's user configuration, <c>.claude.json</c> in the home folder, which Claude Code rewrites as sessions
/// run: the only Theseus code that touches the file. Folder trust patches its own entries through it.
/// </summary>
public sealed class ClaudeConfigFile
{
    private readonly ClaudeJsonFile _file;

    /// <summary>The configuration at a path.</summary>
    public ClaudeConfigFile(string path) => _file = new ClaudeJsonFile(path, "Claude Code's configuration", keepsPrevious: false);

    /// <summary>The file.</summary>
    public string Path => _file.Path;

    /// <summary>The file's text, or null when there is none or it cannot be read.</summary>
    public string? Read() => _file.Read();

    /// <inheritdoc cref="ClaudeJsonFile.Patch"/>
    public ClaudePatchOutcome Patch(Func<string?, JsonObject?> editable, Action<JsonObject> apply, JsonSerializerOptions written) =>
        _file.Patch(editable, apply, written);
}
