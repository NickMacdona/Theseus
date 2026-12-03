using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.Model.Primitives;

/// <summary>
/// Claude Code's own settings, <c>settings.json</c> in its configuration folder: the only Theseus code that touches the
/// file. The guard, auto mode's environment and the stop hook each patch their own keys through it, so none of them
/// writes back what Claude Code, or another of them, changed in the meantime.
/// </summary>
public sealed class ClaudeSettingsFile
{
    private readonly ClaudeJsonFile _file;

    /// <summary>The settings in a Claude Code configuration folder.</summary>
    public ClaudeSettingsFile(string configFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configFolder);
        _file = new ClaudeJsonFile(System.IO.Path.Combine(System.IO.Path.GetFullPath(configFolder), "settings.json"), "Claude Code's settings");
    }

    /// <summary>The file.</summary>
    public string Path => _file.Path;

    /// <summary>The file's text, or null when there is none or it cannot be read.</summary>
    public string? Read() => _file.Read();

    /// <inheritdoc cref="ClaudeJsonFile.Patch"/>
    public ClaudePatchOutcome Patch(Func<string?, JsonObject?> editable, Action<JsonObject> apply, JsonSerializerOptions written) =>
        _file.Patch(editable, apply, written);
}
