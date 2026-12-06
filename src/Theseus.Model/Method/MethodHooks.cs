using System.Text.Json;

namespace Theseus.Model.Method;

/// <summary>Reads the method's <c>hooks.json</c>: what each moment of a session runs.</summary>
public sealed class MethodHooks
{
    private const string Root = "${CLAUDE_PLUGIN_ROOT}/";

    /// <summary>The file's description and its hooks, in file order.</summary>
    /// <exception cref="MethodFormatException">It is not JSON, or not in the shape Claude Code reads.</exception>
    public (string Description, IReadOnlyList<HookEntry> Hooks) Read(MethodFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(file.Text);
        }
        catch (JsonException exception)
        {
            throw new MethodFormatException((int)(exception.LineNumber ?? 0) + 1, "it is not JSON: " + exception.Message);
        }

        using (document)
        {
            JsonElement top = document.RootElement;
            string description = top.TryGetProperty("description", out JsonElement said) && said.ValueKind == JsonValueKind.String
                ? said.GetString() ?? string.Empty
                : string.Empty;

            if (!top.TryGetProperty("hooks", out JsonElement hooks) || hooks.ValueKind != JsonValueKind.Object)
            {
                throw new MethodFormatException(1, "it has no \"hooks\" object");
            }

            List<HookEntry> entries = [];

            foreach (JsonProperty moment in hooks.EnumerateObject())
            {
                foreach (JsonElement group in Array(moment.Value))
                {
                    string? matcher = group.TryGetProperty("matcher", out JsonElement match) ? match.GetString() : null;

                    foreach (JsonElement hook in group.TryGetProperty("hooks", out JsonElement each) ? Array(each) : Enumerable.Empty<JsonElement>())
                    {
                        entries.Add(Entry(moment.Name, matcher, hook));
                    }
                }
            }

            return (description, entries);
        }
    }

    private static HookEntry Entry(string when, string? matcher, JsonElement hook)
    {
        List<string> words = [];

        if (hook.TryGetProperty("args", out JsonElement args) && args.ValueKind == JsonValueKind.Array)
        {
            words.AddRange(args.EnumerateArray().Select(arg => arg.ToString()));
        }
        else if (hook.TryGetProperty("command", out JsonElement command))
        {
            words.AddRange((command.GetString() ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        string script = words.Count > 0 ? words[0].Replace(Root, string.Empty, StringComparison.Ordinal).Trim('"') : string.Empty;
        bool blocks = hook.TryGetProperty("onFailure", out JsonElement failure) && failure.GetString() == "block";

        return new HookEntry(when, matcher, script, string.Join(' ', words.Skip(1)), blocks);
    }

    private static IEnumerable<JsonElement> Array(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : [];
}
