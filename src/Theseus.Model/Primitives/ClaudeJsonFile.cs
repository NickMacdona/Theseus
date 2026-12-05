using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Theseus.Model.Primitives;

/// <summary>
/// The one way Theseus changes a JSON file Claude Code owns. Claude Code rewrites these files while it runs, so Theseus
/// never writes one back as it read it: it patches the keys its caller names and nothing else, reads the file again
/// just before replacing it and starts over if it changed in between, writes only when something differs, and reads it
/// once more to see the patch landed. Where asked, the version the patch replaced is kept beside it as
/// <c>&lt;name&gt;.previous</c>.
/// </summary>
public sealed class ClaudeJsonFile
{
    private const int Attempts = 3;

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly bool _keepsPrevious;

    /// <summary>Over a file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="what">What it is, in plain words: "Claude Code's settings".</param>
    /// <param name="keepsPrevious">Whether the version a patch replaces is kept beside it.</param>
    public ClaudeJsonFile(string path, string what, bool keepsPrevious = true)
    {
        Path = path;
        What = what;
        _keepsPrevious = keepsPrevious;
    }

    /// <summary>The file.</summary>
    public string Path { get; }

    /// <summary>What it is, in plain words.</summary>
    public string What { get; }

    /// <summary>Where the version a patch replaced is kept.</summary>
    public string PreviousPath => Path + ".previous";

    /// <summary>The file's text, or null when there is none or it cannot be read.</summary>
    public string? Read() => Reading().Text;

    /// <summary>
    /// Changes the named keys <paramref name="apply"/> sets, leaving every other key as it is in the file at that moment.
    /// </summary>
    /// <param name="editable">
    /// The file's text as an object that can be changed without losing anything, or null when it cannot be: given null
    /// when there is no file.
    /// </param>
    /// <param name="apply">Sets the caller's own keys, and nothing else.</param>
    /// <param name="written">How the file is written.</param>
    public ClaudePatchOutcome Patch(Func<string?, JsonObject?> editable, Action<JsonObject> apply, JsonSerializerOptions written)
    {
        ArgumentNullException.ThrowIfNull(editable);
        ArgumentNullException.ThrowIfNull(apply);

        bool previousKept = !_keepsPrevious;

        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            (string? text, string? problem) = Reading();

            if (problem is not null)
            {
                return new ClaudePatchOutcome(ClaudePatchKind.Failed, $"Could not read {Path}: {problem}");
            }

            if (editable(text) is not { } settings)
            {
                return ClaudePatchOutcome.NotEditable;
            }

            JsonNode before = settings.DeepClone();
            apply(settings);

            if (JsonNode.DeepEquals(before, settings))
            {
                return ClaudePatchOutcome.Unchanged;
            }

            if (Reading().Text != text)
            {
                continue;
            }

            try
            {
                Replace(settings.ToJsonString(written), keepPrevious: !previousKept);
                previousKept = true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new ClaudePatchOutcome(ClaudePatchKind.Failed, $"Could not write {Path}: {exception.Message}");
            }

            if (Landed(editable, apply))
            {
                return ClaudePatchOutcome.Written;
            }
        }

        return new ClaudePatchOutcome(ClaudePatchKind.Failed, $"{Path} kept changing while Theseus wrote to it, so the change may not have been kept. Try again.");
    }

    private (string? Text, string? Problem) Reading()
    {
        try
        {
            return (File.Exists(Path) ? File.ReadAllText(Path) : null, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, exception.Message);
        }
    }

    // Staged beside the file and moved over it, so Claude Code never reads half a file.
    private void Replace(string text, bool keepPrevious)
    {
        string staged = Path + ".theseus";

        try
        {
            if (System.IO.Path.GetDirectoryName(Path) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            if (keepPrevious && File.Exists(Path))
            {
                File.Copy(Path, PreviousPath, overwrite: true);
            }

            File.WriteAllText(staged, text, Encoding);
            File.Move(staged, Path, overwrite: true);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    private bool Landed(Func<string?, JsonObject?> editable, Action<JsonObject> apply)
    {
        if (editable(Read()) is not { } now)
        {
            return false;
        }

        JsonNode before = now.DeepClone();
        apply(now);

        return JsonNode.DeepEquals(before, now);
    }
}
