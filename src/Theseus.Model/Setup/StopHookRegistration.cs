using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Model.Guards;
using Theseus.Model.Primitives;
using Theseus.Model.Stopping;

namespace Theseus.Model.Setup;

/// <summary>
/// The stop hook registered in Claude Code's settings from the first-run setup, only after the owner has read the exact
/// entry and agreed, as Options › Guards adds a guard's entry. Theseus still never writes those settings on its own
/// initiative: the owner's click is the only way in, and the old file is kept beside the new one as
/// <c>settings.json.previous</c>.
/// </summary>
public sealed class StopHookRegistration
{
    private static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions Compact = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _hookPath;
    private readonly ClaudeSettingsFile _settings;

    /// <summary>The registration in a Claude Code configuration folder, of the hook at <paramref name="hookPath"/>.</summary>
    public StopHookRegistration(string configFolder, string hookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configFolder);

        _hookPath = hookPath;
        _settings = new ClaudeSettingsFile(configFolder);
    }

    /// <summary>Claude Code's settings file.</summary>
    public string SettingsPath => _settings.Path;

    /// <summary>Whether any hook command in the settings runs the Theseus hook, as Help › About checks.</summary>
    public bool IsRegistered => HookInstallation.IsInstalled(Read());

    /// <summary>
    /// The entry that would be added, on one line, for the step to show before anything is asked: the step keeps its lines
    /// sparse (memory's dialog rules), and the confirmation shows it laid out in full.
    /// </summary>
    public string Entry => Entries().ToJsonString(Compact);

    /// <summary>The exact change, for the owner to read; null when registered already or the settings cannot be safely changed.</summary>
    public string? Change() =>
        IsRegistered || Editable(Read()) is null
            ? null
            : $"Add to hooks in {SettingsPath}:{Environment.NewLine}{Entries().ToJsonString(Readable)}";

    /// <summary>Adds the entry, keeping everything else in the settings and the old file beside it.</summary>
    public GuardOutcome Add()
    {
        string? text = Read();

        if (HookInstallation.IsInstalled(text))
        {
            return new GuardOutcome(true, "The stop hook is registered already.");
        }

        ClaudePatchOutcome patched = _settings.Patch(Editable, AddEntries, Readable);

        if (patched.Kind == ClaudePatchKind.Failed)
        {
            return new GuardOutcome(false, patched.Problem!);
        }

        if (patched.Kind == ClaudePatchKind.NotEditable)
        {
            return new GuardOutcome(false,
                $"{SettingsPath} does not read as settings whose hooks can be added to, so nothing was changed. Add the entry by hand.");
        }

        return new GuardOutcome(true,
            $"Registered the stop hook in {SettingsPath}; the old file is kept beside it. Sessions started from now on run it.");
    }

    // Adds this hook's entry to each event's list that lacks it, so applying it twice changes nothing.
    private void AddEntries(JsonObject settings)
    {
        JsonObject hooks = settings["hooks"] as JsonObject ?? new JsonObject();
        settings["hooks"] = hooks;

        foreach (string name in HookInstallation.Events)
        {
            JsonArray list = hooks[name] as JsonArray ?? new JsonArray();
            hooks[name] = list;

            if (!list.Any(entry => JsonNode.DeepEquals(entry, EventEntry())))
            {
                list.Add(EventEntry());
            }
        }
    }

    private JsonObject Entries()
    {
        JsonObject entries = new JsonObject();

        foreach (string name in HookInstallation.Events)
        {
            entries[name] = new JsonArray(EventEntry());
        }

        return entries;
    }

    // Quoted inside the command: a shell reads an unquoted C:\Program Files\... as two words (HookInstallation.Snippet).
    private JsonObject EventEntry() => new()
    {
        ["hooks"] = new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["command"] = $"\"{_hookPath}\"",
        }),
    };

    // The settings as an object the entries can be added to without losing anything, or null: unreadable, a duplicate key,
    // or hooks or one of its event lists of another shape, which a rewrite would replace.
    private static JsonObject? Editable(string? text)
    {
        if (text is null)
        {
            return new JsonObject();
        }

        try
        {
            using JsonDocument strict = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });

            if (JsonNode.Parse(text) is not JsonObject settings)
            {
                return null;
            }

            return settings["hooks"] switch
            {
                null => settings,
                JsonObject hooks when HookInstallation.Events.All(name => hooks[name] is null or JsonArray) => settings,
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? Read() => _settings.Read();
}
