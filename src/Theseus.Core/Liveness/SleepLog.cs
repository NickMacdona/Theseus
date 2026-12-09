using System.Globalization;
using System.Text;
using System.Text.Json;
using Theseus.Core.Abstractions;

namespace Theseus.Core.Liveness;

/// <inheritdoc cref="ISleepLog"/>
public sealed class SleepLog : ISleepLog
{
    public const string FileName = "sleep.jsonl";

    private const string StartProperty = "start";
    private const string EndProperty = "end";
    private const string SourceProperty = "source";

    private readonly SemaphoreSlim _io = new(1, 1);
    private readonly Lock _gate = new();
    private readonly List<SleepInterval> _sleeps = [];
    private volatile bool _loaded;

    public SleepLog(string path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException($"The sleep record path '{path}' is not a full path.", nameof(path));
        }

        Path = path;
    }

    public string Path { get; }

    public static string PathIn(TheseusPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return System.IO.Path.Combine(paths.PowerDirectory, FileName);
    }

    /// <summary>One line of the file, without its newline.</summary>
    public static string Line(SleepInterval sleep)
    {
        ArgumentNullException.ThrowIfNull(sleep);

        using MemoryStream buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString(StartProperty, Iso(sleep.StartUtc));
            writer.WriteString(EndProperty, Iso(sleep.EndUtc));
            writer.WriteString(SourceProperty, sleep.Source);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public async Task<IReadOnlyList<SleepInterval>> OverlappingAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            return [.. _sleeps.Where(sleep => sleep.Overlaps(fromUtc, toUtc))];
        }
    }

    public async Task<TimeSpan> AwakeBetweenAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        if (toUtc <= fromUtc)
        {
            return TimeSpan.Zero;
        }

        IReadOnlyList<SleepInterval> overlapping = await OverlappingAsync(fromUtc, toUtc, cancellationToken).ConfigureAwait(false);
        TimeSpan asleep = TimeSpan.Zero;
        DateTimeOffset covered = fromUtc;

        // Sorted by start; two lines written by another process may overlap, and no instant is subtracted twice.
        foreach (SleepInterval sleep in overlapping)
        {
            DateTimeOffset start = sleep.StartUtc > covered ? sleep.StartUtc : covered;
            DateTimeOffset end = sleep.EndUtc < toUtc ? sleep.EndUtc : toUtc;

            if (end > start)
            {
                asleep += end - start;
                covered = end;
            }
        }

        return toUtc - fromUtc - asleep;
    }

    public async Task<bool> RecordAsync(SleepInterval sleep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sleep);

        if (sleep.EndUtc <= sleep.StartUtc)
        {
            throw new ArgumentException($"A sleep must end after it starts; this one runs from {Iso(sleep.StartUtc)} to {Iso(sleep.EndUtc)}.", nameof(sleep));
        }

        await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
        await _io.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            lock (_gate)
            {
                if (_sleeps.Any(known => known.Overlaps(sleep.StartUtc, sleep.EndUtc)))
                {
                    return false;
                }
            }

            byte[] bytes = Encoding.UTF8.GetBytes(Line(sleep) + "\n");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);

            // One write of the whole line, so a reader in another process sees all of it or none of it.
            await using (FileStream stream = new(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete,
                             bufferSize: 1, useAsync: true))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            lock (_gate)
            {
                Insert(sleep);
            }

            return true;
        }
        finally
        {
            _io.Release();
        }
    }

    /// <summary>Every complete line of the file. A last line without its newline is an append still being written, and is left for later.</summary>
    /// <exception cref="InvalidDataException">A complete line cannot be read.</exception>
    public static async Task<IReadOnlyList<SleepInterval>> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        string text;

        try
        {
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096, useAsync: true);
            using StreamReader reader = new(stream, Encoding.UTF8);
            text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }

        List<SleepInterval> sleeps = [];
        int complete = text.LastIndexOf('\n') + 1;
        string[] lines = text[..complete].Split('\n');

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].TrimEnd('\r');

            if (!string.IsNullOrWhiteSpace(line))
            {
                sleeps.Add(Parse(path, index + 1, line));
            }
        }

        return sleeps;
    }

    private static SleepInterval Parse(string path, int number, string line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("it is not a JSON object");
            }

            DateTimeOffset start = Instant(root, StartProperty);
            DateTimeOffset end = Instant(root, EndProperty);
            string source = root.TryGetProperty(SourceProperty, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()!
                : "unknown";

            if (end <= start)
            {
                throw new InvalidDataException("it ends before it starts");
            }

            return new SleepInterval(start, end, source);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            throw new InvalidDataException($"The sleep record {path} cannot be read at line {number}: {exception.Message}", exception);
        }
    }

    private static DateTimeOffset Instant(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException($"it has no \"{name}\" string");
        }

        if (!DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsed))
        {
            throw new InvalidDataException($"\"{name}\" is not an ISO 8601 instant");
        }

        return parsed;
    }

    private static string Iso(DateTimeOffset instant) => instant.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return;
        }

        await _io.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_loaded)
            {
                return;
            }

            IReadOnlyList<SleepInterval> read = await ReadFileAsync(Path, cancellationToken).ConfigureAwait(false);

            lock (_gate)
            {
                foreach (SleepInterval sleep in read)
                {
                    Insert(sleep);
                }
            }

            _loaded = true;
        }
        finally
        {
            _io.Release();
        }
    }

    private void Insert(SleepInterval sleep)
    {
        int index = _sleeps.FindLastIndex(known => known.StartUtc <= sleep.StartUtc) + 1;
        _sleeps.Insert(index, sleep);
    }
}
