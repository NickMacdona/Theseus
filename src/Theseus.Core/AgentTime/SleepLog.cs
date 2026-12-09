using System.Globalization;
using System.Text.Json;

namespace Theseus.Core.AgentTime;

/// <summary>
/// The intervals the machine was asleep, which never count as agent time. With no file there are
/// none. Only what was appended since the last read is parsed.
/// </summary>
public sealed class SleepLog
{
    private readonly TailedFile _file;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<UtcSpan> _intervals = [];

    public SleepLog(string sleepFile) => _file = new TailedFile(sleepFile);

    /// <summary>Every interval recorded so far, ordered by start.</summary>
    /// <exception cref="InvalidDataException">A complete line of the file is not an interval.</exception>
    public async Task<IReadOnlyList<UtcSpan>> ReadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            (IReadOnlyList<string> lines, bool restarted) = await _file.ReadNewAsync(cancellationToken).ConfigureAwait(false);

            if (lines.Count == 0 && !restarted)
            {
                return _intervals;
            }

            List<UtcSpan> intervals = restarted ? [] : [.. _intervals];

            foreach (string line in lines)
            {
                intervals.Add(Parse(line));
            }

            intervals.Sort((left, right) => left.Start.CompareTo(right.Start));
            _intervals = intervals;

            return _intervals;
        }
        finally
        {
            _gate.Release();
        }
    }

    private UtcSpan Parse(string line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object
                && Instant(root, "start") is { } start
                && Instant(root, "end") is { } end
                && end >= start)
            {
                return new UtcSpan(start, end);
            }
        }
        catch (JsonException)
        {
        }

        throw new InvalidDataException(
            $"The sleep log {_file.Path} has a line that is not {{\"start\":\"<ISO UTC>\",\"end\":\"<ISO UTC>\"}} with end at or after start: {line}");
    }

    private static DateTimeOffset? Instant(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsed)
            ? parsed.ToUniversalTime()
            : null;
}
