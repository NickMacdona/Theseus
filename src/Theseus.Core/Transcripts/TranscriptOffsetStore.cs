using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Transcripts;

internal sealed record TranscriptFileOffset(long Offset, long Length, DateTime LastWriteUtc, string Identity);

internal sealed record TranscriptMetaStamp(long Length, DateTime LastWriteUtc);

internal sealed record TranscriptOffsetsDocument(
    int Version,
    Dictionary<string, TranscriptFileOffset>? Files,
    Dictionary<string, TranscriptMetaStamp>? Metas);

internal sealed class TranscriptOffsets
{
    public Dictionary<string, TranscriptFileOffset> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, TranscriptMetaStamp> Metas { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsDirty { get; set; }
}

/// <summary>
/// The follower's read positions, keyed by transcript path. A missing file is a first run; a file
/// that is present but unreadable is an error, because starting again from zero would replay every
/// transcript on the board to every observer.
/// </summary>
internal sealed class TranscriptOffsetStore(string path)
{
    public const int Version = 1;

    public string Path { get; } = path;

    public async Task<TranscriptOffsets> LoadAsync(CancellationToken cancellationToken)
    {
        TranscriptOffsets offsets = new();
        if (!File.Exists(Path))
        {
            return offsets;
        }

        TranscriptOffsetsDocument? document;
        try
        {
            await using FileStream stream = new(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096, useAsync: true);
            document = await JsonSerializer.DeserializeAsync<TranscriptOffsetsDocument>(stream, TheseusJson.Readable, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException(
                $"The transcript offsets file {Path} cannot be read: {exception.Message} Fix or delete it; deleting it replays every followed transcript from the start.",
                exception);
        }

        if (document is null || document.Version != Version || document.Files is null || document.Metas is null)
        {
            throw new InvalidDataException(
                $"The transcript offsets file {Path} is not a version {Version} offsets file. Fix or delete it; deleting it replays every followed transcript from the start.");
        }

        foreach (KeyValuePair<string, TranscriptFileOffset> file in document.Files)
        {
            offsets.Files[file.Key] = file.Value;
        }

        foreach (KeyValuePair<string, TranscriptMetaStamp> meta in document.Metas)
        {
            offsets.Metas[meta.Key] = meta.Value;
        }

        return offsets;
    }

    public void Save(TranscriptOffsets offsets)
    {
        TranscriptOffsetsDocument document = new(Version, offsets.Files, offsets.Metas);
        AtomicFile.WriteAllText(Path, JsonSerializer.Serialize(document, TheseusJson.Readable));
        offsets.IsDirty = false;
    }
}
