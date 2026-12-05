using System.Text;
using System.Text.Json;
using Theseus.Model.Diagnostics;

namespace Theseus.Model.Persistence;

/// <summary>
/// The one append-only log: a file of one JSON object per line, appended and never rewritten. Appends are serialised in
/// this process and share the file with everyone else, giving way briefly to whoever holds it; a line cut off by a
/// crash is ended before the next is written, so it costs one record and not two. A line this build cannot read is
/// skipped rather than failing the file, and a write that fails in the end is logged rather than thrown, because losing
/// one record must not stop the work it records.
/// </summary>
/// <typeparam name="T">What each line holds; <see cref="JsonElement"/> for a log of more than one shape.</typeparam>
public sealed class JsonLinesLog<T>
{
    private const int Attempts = 4;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(50);
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _gate = new();
    private (FileStamp Stamp, IReadOnlyList<string> Lines)? _lines;
    private (FileStamp Stamp, IReadOnlyList<T> Records)? _records;

    /// <summary>Creates a log over a path.</summary>
    public JsonLinesLog(string filePath) => FilePath = filePath;

    /// <summary>Where the file is.</summary>
    public string FilePath { get; }

    /// <summary>Adds records to the end of the file; whether they were written.</summary>
    public bool Append(params IReadOnlyList<T> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        return records.Count == 0
            || AppendText(string.Concat(records.Select(record => JsonSerializer.Serialize(record, TheseusJson.Compact) + "\n")), records.Count);
    }

    /// <summary>Adds a record of another shape the same file holds, such as an ending beside its runs; whether it was written.</summary>
    public bool AppendOther<TOther>(TOther record) =>
        AppendText(JsonSerializer.Serialize(record, TheseusJson.Compact) + "\n", 1);

    /// <summary>Every record in the file that can be read, in the order written.</summary>
    public IReadOnlyList<T> Read()
    {
        FileStamp stamp = AtomicFile.Stamp(FilePath);

        lock (_gate)
        {
            if (_records is { } cached && cached.Stamp == stamp)
            {
                return cached.Records;
            }
        }

        IReadOnlyList<T> records = Parse(Lines());

        lock (_gate)
        {
            _records = (stamp, records);
        }

        return records;
    }

    private List<T> Parse(IReadOnlyList<string> lines)
    {
        List<T> records = [];

        foreach (string line in lines)
        {
            try
            {
                if (JsonSerializer.Deserialize<T>(line, TheseusJson.Compact) is { } record)
                {
                    records.Add(record);
                }
            }
            catch (JsonException exception)
            {
                TheseusLog.Debug("Skipped a line of {Path} that could not be read: {Reason}", FilePath, exception.Message);
            }
        }

        return records;
    }

    /// <summary>Every non-empty line of the file, trimmed, in the order written, for a log that holds more than one shape.</summary>
    public IReadOnlyList<string> Lines()
    {
        lock (_gate)
        {
            FileStamp stamp = AtomicFile.Stamp(FilePath);

            if (_lines is { } cached && cached.Stamp == stamp)
            {
                return cached.Lines;
            }

            string? text = AtomicFile.TryReadAllText(FilePath);
            IReadOnlyList<string> lines = string.IsNullOrWhiteSpace(text)
                ? []
                : [.. text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];
            _lines = (stamp, lines);

            return lines;
        }
    }

    private bool AppendText(string text, int count)
    {
        lock (_gate)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (Path.GetDirectoryName(FilePath) is { Length: > 0 } directory)
                    {
                        Directory.CreateDirectory(directory);
                    }

                    using FileStream file = new(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

                    if (EndsMidLine(file))
                    {
                        text = "\n" + text;
                    }

                    file.Seek(0, SeekOrigin.End);
                    file.Write(Encoding.GetBytes(text));

                    return true;
                }
                catch (IOException) when (attempt < Attempts - 1)
                {
                    Thread.Sleep(RetryDelay);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    TheseusLog.Warning(exception, "Could not write {Count} record(s) to {Path}", count, FilePath);

                    return false;
                }
            }
        }
    }

    private static bool EndsMidLine(FileStream file)
    {
        if (file.Length == 0)
        {
            return false;
        }

        file.Seek(-1, SeekOrigin.End);

        return file.ReadByte() != '\n';
    }
}
