using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Pack;
using Theseus.Core.Persistence;

namespace Theseus.Core.Locks;

/// <summary>
/// The two lock files and their shapes. Both are read with a document rather than the serialiser:
/// the guard hook reads them on every shell tool call, and the serialiser's first use is costly.
/// </summary>
public static class LockFiles
{
    public const int SchemaVersion = 1;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string DefinitionsJson(IReadOnlyList<PackLock> locks)
    {
        ArgumentNullException.ThrowIfNull(locks);

        return new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["locks"] = new JsonArray([.. locks.Select(packLock => (JsonNode?)new JsonObject
            {
                ["name"] = packLock.Name,
                ["commandPatterns"] = new JsonArray([.. packLock.CommandPatterns.Select(pattern => (JsonNode?)pattern)]),
            })]),
        }.ToJsonString(TheseusJson.Readable);
    }

    /// <exception cref="LockFileException">The file is missing, unreadable or not a definitions file.</exception>
    public static IReadOnlyList<PackLock> ReadDefinitions(string path)
    {
        using JsonDocument document = Parse(path, "lock definitions");
        List<PackLock> locks = [];

        foreach (JsonElement entry in Locks(document, path))
        {
            string name = Text(entry, "name", path) ?? throw Shape(path, "a lock has no name");

            if (!entry.TryGetProperty("commandPatterns", out JsonElement patterns) || patterns.ValueKind != JsonValueKind.Array)
            {
                throw Shape(path, $"lock {name} has no commandPatterns array");
            }

            List<string> read = [];

            foreach (JsonElement pattern in patterns.EnumerateArray())
            {
                read.Add(pattern.ValueKind == JsonValueKind.String
                    ? pattern.GetString()!
                    : throw Shape(path, $"a command pattern of lock {name} is not a string"));
            }

            locks.Add(new PackLock(name, read));
        }

        return locks;
    }

    public static string StateJson(IEnumerable<LockState> locks)
    {
        ArgumentNullException.ThrowIfNull(locks);

        return new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["locks"] = new JsonArray([.. locks.Select(state => (JsonNode?)new JsonObject
            {
                ["name"] = state.Name,
                ["holder"] = state.Holder is { } holder
                    ? new JsonObject
                    {
                        ["cardKey"] = holder.CardKey,
                        ["cardTitle"] = holder.CardTitle,
                        ["sessionId"] = holder.SessionId,
                        ["sinceUtc"] = Time(holder.SinceUtc),
                    }
                    : null,
                ["waiting"] = new JsonArray([.. state.Waiting.Select(waiter => (JsonNode?)new JsonObject
                {
                    ["cardKey"] = waiter.CardKey,
                    ["cardTitle"] = waiter.CardTitle,
                    ["askedUtc"] = Time(waiter.AskedUtc),
                })]),
            })]),
        }.ToJsonString(TheseusJson.Readable);
    }

    /// <exception cref="LockFileException">The file is missing, unreadable or not a lock state file.</exception>
    public static IReadOnlyList<LockState> ReadState(string path)
    {
        using JsonDocument document = Parse(path, "lock state");
        List<LockState> locks = [];

        foreach (JsonElement entry in Locks(document, path))
        {
            string name = Text(entry, "name", path) ?? throw Shape(path, "a lock has no name");
            LockHolder? holder = null;

            if (entry.TryGetProperty("holder", out JsonElement held) && held.ValueKind != JsonValueKind.Null)
            {
                holder = new LockHolder(
                    Text(held, "cardKey", path) ?? throw Shape(path, $"the holder of lock {name} has no cardKey"),
                    Text(held, "cardTitle", path) ?? string.Empty,
                    Text(held, "sessionId", path),
                    Time(held, "sinceUtc", path));
            }

            if (!entry.TryGetProperty("waiting", out JsonElement waiting) || waiting.ValueKind != JsonValueKind.Array)
            {
                throw Shape(path, $"lock {name} has no waiting array");
            }

            List<LockWaiter> waiters = [];

            foreach (JsonElement waiter in waiting.EnumerateArray())
            {
                waiters.Add(new LockWaiter(
                    Text(waiter, "cardKey", path) ?? throw Shape(path, $"a card waiting for lock {name} has no cardKey"),
                    Text(waiter, "cardTitle", path) ?? string.Empty,
                    Time(waiter, "askedUtc", path)));
            }

            locks.Add(new LockState(name, holder, waiters));
        }

        return locks;
    }

    /// <summary>Reads a file without blocking the board while it replaces it.</summary>
    /// <exception cref="LockFileException">The file is missing or cannot be read.</exception>
    public static string ReadShared(string path, string what)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream, Utf8, detectEncodingFromByteOrderMarks: true);

            return reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new LockFileException(path, $"the {what} file {path} does not exist", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LockFileException(path, $"the {what} file {path} could not be read: {exception.Message}", exception);
        }
    }

    private static JsonDocument Parse(string path, string what)
    {
        string text = ReadShared(path, what);

        try
        {
            JsonDocument document = JsonDocument.Parse(text);

            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("schemaVersion", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out int number)
                || number != SchemaVersion)
            {
                document.Dispose();
                throw new LockFileException(path, $"the {what} file {path} is not schema version {SchemaVersion}");
            }

            return document;
        }
        catch (JsonException exception)
        {
            throw new LockFileException(path, $"the {what} file {path} is not valid JSON: {exception.Message}", exception);
        }
    }

    private static JsonElement.ArrayEnumerator Locks(JsonDocument document, string path) =>
        document.RootElement.TryGetProperty("locks", out JsonElement locks) && locks.ValueKind == JsonValueKind.Array
            ? locks.EnumerateArray()
            : throw Shape(path, "it has no locks array");

    private static string? Text(JsonElement element, string name, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Shape(path, "an entry is not an object");
        }

        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static DateTimeOffset Time(JsonElement element, string name, string path) =>
        Text(element, name, path) is { } text
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time)
            ? time
            : throw Shape(path, $"{name} is missing or not a time");

    private static string Time(DateTimeOffset time) => time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static LockFileException Shape(string path, string problem) =>
        new(path, $"the lock file {path} is not in the expected shape: {problem}");
}
