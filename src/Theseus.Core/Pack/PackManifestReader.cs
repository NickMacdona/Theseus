using System.Text.Json;
using System.Text.RegularExpressions;

namespace Theseus.Core.Pack;

internal sealed class PackManifestReader
{
    private const int SupportedSchema = 1;
    private const int MinimumTimeoutSeconds = 1;
    private const int MaximumTimeoutSeconds = 3600;

    private static readonly Regex NamePattern = new("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant);
    private static readonly Regex UriPattern = new("^[A-Za-z][A-Za-z0-9+.-]+://", RegexOptions.CultureInvariant);
    private static readonly Regex SimpleKeyPattern = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    private static readonly TimeSpan RegexCheckTimeout = TimeSpan.FromSeconds(1);

    private static readonly string[] TopLevelProperties =
        ["schema", "name", "launcher", "eventSources", "actions", "guards", "stages", "locks"];
    private static readonly string[] LauncherProperties = ["command", "args"];
    private static readonly string[] EventSourceProperties = ["name", "command", "args"];
    private static readonly string[] ActionProperties = ["name", "command", "args", "timeoutSeconds"];
    private static readonly string[] GuardProperties = ["name", "event", "matcher", "command", "args"];
    private static readonly string[] StageProperties = ["name", "holdsLocks", "facts"];
    private static readonly string[] LockProperties = ["name", "commandPatterns"];

    private readonly string _root;
    private readonly string _rootPrefix;
    private readonly List<PackError> _errors = [];

    public PackManifestReader(string root)
    {
        _root = root;
        _rootPrefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
    }

    public IReadOnlyList<PackError> Errors => _errors;

    public PackManifest? Read(JsonElement manifest)
    {
        if (manifest.ValueKind != JsonValueKind.Object)
        {
            Error("$", "The manifest must be a JSON object.");
            return null;
        }

        Dictionary<string, JsonElement> properties = Properties(manifest, "$", TopLevelProperties);

        ReadSchema(properties);
        string? name = RequiredName(properties, "$");

        PackLauncher? launcher = properties.TryGetValue("launcher", out JsonElement launcherElement)
            ? ReadLauncher(launcherElement, "$.launcher")
            : null;
        List<PackEventSource> eventSources = ReadSection(properties, "eventSources", ReadEventSource);
        List<PackAction> actions = ReadSection(properties, "actions", ReadAction);
        List<PackGuard> guards = ReadSection(properties, "guards", ReadGuard);
        List<PackLock> locks = ReadSection(properties, "locks", ReadLock);
        HashSet<string> lockNames = new(locks.Select(packLock => packLock.Name), StringComparer.OrdinalIgnoreCase);
        List<PackStage> stages = ReadSection(properties, "stages", (element, path) => ReadStage(element, path, lockNames));

        if (_errors.Count > 0 || name is null)
        {
            return null;
        }

        return new PackManifest(_root, name, launcher, eventSources, actions, guards, stages, locks);
    }

    private void ReadSchema(Dictionary<string, JsonElement> properties)
    {
        if (!properties.TryGetValue("schema", out JsonElement schema))
        {
            Error("$.schema", $"Required. The supported schema is {SupportedSchema}.");
            return;
        }

        if (schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int value) || value != SupportedSchema)
        {
            Error("$.schema", $"Unsupported schema {schema.GetRawText()}. The supported schema is {SupportedSchema}.");
        }
    }

    private List<T> ReadSection<T>(
        Dictionary<string, JsonElement> properties,
        string section,
        Func<JsonElement, string, T?> readEntry)
        where T : class
    {
        List<T> entries = [];
        if (!properties.TryGetValue(section, out JsonElement array))
        {
            return entries;
        }

        string sectionPath = $"$.{section}";
        if (array.ValueKind != JsonValueKind.Array)
        {
            Error(sectionPath, "Must be an array.");
            return entries;
        }

        Dictionary<string, string> namesSeen = new(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (JsonElement element in array.EnumerateArray())
        {
            string entryPath = $"{sectionPath}[{index}]";
            index++;

            if (element.ValueKind != JsonValueKind.Object)
            {
                Error(entryPath, "Must be an object.");
                continue;
            }

            if (element.TryGetProperty("name", out JsonElement nameElement)
                && nameElement.ValueKind == JsonValueKind.String
                && nameElement.GetString() is { Length: > 0 } entryName)
            {
                if (namesSeen.TryGetValue(entryName, out string? firstPath))
                {
                    Error($"{entryPath}.name",
                        $"Duplicate name '{entryName}': already used at {firstPath}. Names are unique within {section}, ignoring case.");
                }
                else
                {
                    namesSeen[entryName] = $"{entryPath}.name";
                }
            }

            T? entry = readEntry(element, entryPath);
            if (entry is not null)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private PackLauncher? ReadLauncher(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            Error(path, "Must be an object.");
            return null;
        }

        Dictionary<string, JsonElement> properties = Properties(element, path, LauncherProperties);
        (string Command, IReadOnlyList<string> Arguments)? command = ReadCommand(properties, path);

        return command is { } resolved ? new PackLauncher(_root, resolved.Command, resolved.Arguments) : null;
    }

    private PackEventSource? ReadEventSource(JsonElement element, string path)
    {
        Dictionary<string, JsonElement> properties = Properties(element, path, EventSourceProperties);
        string? name = RequiredName(properties, path);
        (string Command, IReadOnlyList<string> Arguments)? command = ReadCommand(properties, path);

        return name is not null && command is { } resolved
            ? new PackEventSource(name, _root, resolved.Command, resolved.Arguments)
            : null;
    }

    private PackAction? ReadAction(JsonElement element, string path)
    {
        Dictionary<string, JsonElement> properties = Properties(element, path, ActionProperties);
        string? name = RequiredName(properties, path);
        (string Command, IReadOnlyList<string> Arguments)? command = ReadCommand(properties, path);
        TimeSpan? timeout = ReadTimeout(properties, path);

        return name is not null && command is { } resolved && timeout is { } validTimeout
            ? new PackAction(name, _root, resolved.Command, resolved.Arguments, validTimeout)
            : null;
    }

    private TimeSpan? ReadTimeout(Dictionary<string, JsonElement> properties, string path)
    {
        if (!properties.TryGetValue("timeoutSeconds", out JsonElement element))
        {
            return PackAction.DefaultTimeout;
        }

        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt32(out int seconds)
            || seconds < MinimumTimeoutSeconds
            || seconds > MaximumTimeoutSeconds)
        {
            Error($"{path}.timeoutSeconds",
                $"Must be a whole number of seconds from {MinimumTimeoutSeconds} to {MaximumTimeoutSeconds}; found {element.GetRawText()}.");
            return null;
        }

        return TimeSpan.FromSeconds(seconds);
    }

    private PackGuard? ReadGuard(JsonElement element, string path)
    {
        Dictionary<string, JsonElement> properties = Properties(element, path, GuardProperties);
        string? name = RequiredName(properties, path);
        string? hookEvent = RequiredString(properties, "event", path);
        if (hookEvent is not null && !PackGuard.SupportedEvents.Contains(hookEvent, StringComparer.Ordinal))
        {
            Error($"{path}.event",
                $"Unsupported event '{hookEvent}'. Supported events are {string.Join(", ", PackGuard.SupportedEvents)}.");
            hookEvent = null;
        }

        string? matcher = null;
        bool matcherValid = true;
        if (properties.TryGetValue("matcher", out JsonElement matcherElement))
        {
            matcher = StringValue(matcherElement, $"{path}.matcher");
            matcherValid = matcher is not null && IsValidRegex(matcher, $"{path}.matcher");
        }

        (string Command, IReadOnlyList<string> Arguments)? command = ReadCommand(properties, path);

        return name is not null && hookEvent is not null && matcherValid && command is { } resolved
            ? new PackGuard(name, _root, hookEvent, matcher, resolved.Command, resolved.Arguments)
            : null;
    }

    private PackStage? ReadStage(JsonElement element, string path, HashSet<string> lockNames)
    {
        Dictionary<string, JsonElement> properties = Properties(element, path, StageProperties);
        string? name = RequiredName(properties, path);
        bool valid = name is not null;

        List<string> holdsLocks = [];
        if (properties.TryGetValue("holdsLocks", out JsonElement locksElement))
        {
            List<string>? lockReferences = StringArray(locksElement, $"{path}.holdsLocks");
            valid &= lockReferences is not null;
            for (int index = 0; lockReferences is not null && index < lockReferences.Count; index++)
            {
                if (!lockNames.Contains(lockReferences[index]))
                {
                    Error($"{path}.holdsLocks[{index}]", $"'{lockReferences[index]}' is not a declared lock.");
                    valid = false;
                }
            }

            holdsLocks = lockReferences ?? [];
        }

        Dictionary<string, string> facts = [];
        if (properties.TryGetValue("facts", out JsonElement factsElement))
        {
            if (factsElement.ValueKind != JsonValueKind.Object)
            {
                Error($"{path}.facts", "Must be an object of string values.");
                valid = false;
            }
            else
            {
                foreach (JsonProperty fact in factsElement.EnumerateObject())
                {
                    string factPath = $"{path}.facts{PropertySegment(fact.Name)}";
                    string? value = StringValue(fact.Value, factPath);
                    if (value is null || !IsAcceptableFact(value, factPath))
                    {
                        valid = false;
                        continue;
                    }

                    facts[fact.Name] = value;
                }
            }
        }

        return valid && name is not null ? new PackStage(name, holdsLocks, facts) : null;
    }

    private PackLock? ReadLock(JsonElement element, string path)
    {
        Dictionary<string, JsonElement> properties = Properties(element, path, LockProperties);
        string? name = RequiredName(properties, path);

        string patternsPath = $"{path}.commandPatterns";
        if (!properties.TryGetValue("commandPatterns", out JsonElement patternsElement))
        {
            Error(patternsPath, "Required: at least one command pattern.");
            return null;
        }

        List<string>? patterns = StringArray(patternsElement, patternsPath);
        if (patterns is null)
        {
            return null;
        }

        if (patterns.Count == 0)
        {
            Error(patternsPath, "Must hold at least one command pattern.");
            return null;
        }

        bool valid = true;
        for (int index = 0; index < patterns.Count; index++)
        {
            string patternPath = $"{patternsPath}[{index}]";
            if (patterns[index].Length == 0)
            {
                Error(patternPath, "Must not be empty.");
                valid = false;
            }
            else
            {
                valid &= IsValidRegex(patterns[index], patternPath);
            }
        }

        return valid && name is not null ? new PackLock(name, patterns) : null;
    }

    private (string Command, IReadOnlyList<string> Arguments)? ReadCommand(Dictionary<string, JsonElement> properties, string path)
    {
        string? command = RequiredString(properties, "command", path);
        string? resolvedCommand = command is null ? null : ResolveCommandValue(command, $"{path}.command", isCommand: true);

        List<string> resolvedArguments = [];
        bool argumentsValid = true;
        if (properties.TryGetValue("args", out JsonElement argsElement))
        {
            List<string>? arguments = StringArray(argsElement, $"{path}.args");
            argumentsValid = arguments is not null;
            for (int index = 0; arguments is not null && index < arguments.Count; index++)
            {
                string? resolved = ResolveCommandValue(arguments[index], $"{path}.args[{index}]", isCommand: false);
                argumentsValid &= resolved is not null;
                resolvedArguments.Add(resolved ?? arguments[index]);
            }
        }

        return resolvedCommand is not null && argumentsValid ? (resolvedCommand, resolvedArguments) : null;
    }

    private string? ResolveCommandValue(string value, string path, bool isCommand)
    {
        if (!isCommand && (value.StartsWith('-') || UriPattern.IsMatch(value)))
        {
            return value;
        }

        if (Path.IsPathRooted(value))
        {
            Error(path, $"'{value}' is a rooted path. Paths must be relative to the pack root.");
            return null;
        }

        bool looksLikePath = HasSeparator(value) || value == ".." || ExistsUnderRoot(value);
        if (!looksLikePath)
        {
            return value;
        }

        string? resolved = ResolveInsideRoot(value, path);
        if (resolved is null)
        {
            return null;
        }

        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            Error(path, $"'{value}' resolves to '{resolved}', which does not exist.");
            return null;
        }

        return resolved;
    }

    private bool IsAcceptableFact(string value, string path)
    {
        if (UriPattern.IsMatch(value))
        {
            return true;
        }

        if (Path.IsPathRooted(value))
        {
            Error(path, $"'{value}' is a rooted path. Paths must be relative to the pack root.");
            return false;
        }

        return !(HasSeparator(value) || value.StartsWith("..", StringComparison.Ordinal))
            || ResolveInsideRoot(value, path) is not null;
    }

    private string? ResolveInsideRoot(string value, string path)
    {
        string resolved = Path.GetFullPath(Path.Combine(_root, value));
        bool inside = string.Equals(resolved, _root, StringComparison.OrdinalIgnoreCase)
            || resolved.StartsWith(_rootPrefix, StringComparison.OrdinalIgnoreCase);
        if (!inside)
        {
            Error(path, $"'{value}' escapes the pack root.");
            return null;
        }

        return resolved;
    }

    private bool ExistsUnderRoot(string value)
    {
        string candidate = Path.Combine(_root, value);
        return File.Exists(candidate) || Directory.Exists(candidate);
    }

    private static bool HasSeparator(string value) => value.Contains('/') || value.Contains('\\');

    private bool IsValidRegex(string pattern, string path)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.None, RegexCheckTimeout);
            return true;
        }
        catch (ArgumentException exception)
        {
            Error(path, $"'{pattern}' is not a valid regular expression: {exception.Message}");
            return false;
        }
    }

    private string? RequiredName(Dictionary<string, JsonElement> properties, string path)
    {
        string? name = RequiredString(properties, "name", path);
        if (name is not null && !NamePattern.IsMatch(name))
        {
            Error($"{path}.name", $"'{name}' may only contain letters, digits, dot, dash and underscore.");
            return null;
        }

        return name;
    }

    private string? RequiredString(Dictionary<string, JsonElement> properties, string key, string path)
    {
        string valuePath = $"{path}.{key}";
        if (!properties.TryGetValue(key, out JsonElement element))
        {
            Error(valuePath, "Required.");
            return null;
        }

        string? value = StringValue(element, valuePath);
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            Error(valuePath, "Must not be empty.");
            return null;
        }

        return value;
    }

    private string? StringValue(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            Error(path, $"Must be a string; found {element.ValueKind.ToString().ToLowerInvariant()}.");
            return null;
        }

        return element.GetString();
    }

    private List<string>? StringArray(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            Error(path, "Must be an array of strings.");
            return null;
        }

        List<string> values = [];
        bool valid = true;
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            string? value = StringValue(item, $"{path}[{index}]");
            index++;
            if (value is null)
            {
                valid = false;
                continue;
            }

            values.Add(value);
        }

        return valid ? values : null;
    }

    private Dictionary<string, JsonElement> Properties(JsonElement element, string path, string[] allowed)
    {
        Dictionary<string, JsonElement> properties = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string propertyPath = $"{path}{PropertySegment(property.Name)}";
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                Error(propertyPath, $"Unknown property '{property.Name}'. Expected one of: {string.Join(", ", allowed)}.");
                continue;
            }

            if (!properties.TryAdd(property.Name, property.Value))
            {
                Error(propertyPath, $"Property '{property.Name}' appears more than once.");
            }
        }

        return properties;
    }

    private static string PropertySegment(string name) =>
        SimpleKeyPattern.IsMatch(name) ? $".{name}" : $"['{name.Replace("'", "\\'", StringComparison.Ordinal)}']";

    private void Error(string path, string message) => _errors.Add(new PackError(path, message));
}
