using System.Buffers;

namespace Theseus.Core.Transcripts;

internal interface ITranscriptLineSink
{
    void Lines(IReadOnlyList<TranscriptLine> lines, long endOffset);

    void Malformed(long byteOffset, long endOffset);
}

internal sealed record TranscriptReadOutcome(long EndOffset, long BytesRead, int Lines, int Malformed);

/// <summary>
/// Streams the complete lines of a file from an offset through one pooled buffer, handing them on
/// in batches. Memory is bounded by the batch limits plus the longest single line.
/// </summary>
internal static class TranscriptLineReader
{
    public const int MaxBatchLines = 2000;

    public const int MaxBatchBytes = 4 * 1024 * 1024;

    private const int ChunkSize = 1024 * 1024;

    public static async Task<TranscriptReadOutcome> ReadAsync(
        Func<string, Stream> openRead, string path, long startOffset, ITranscriptLineSink sink, CancellationToken cancellationToken)
    {
        await using Stream stream = openRead(path);
        stream.Seek(startOffset, SeekOrigin.Begin);

        byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        List<TranscriptLine> batch = [];
        long batchBytes = 0;
        long bufferStart = startOffset;
        long consumed = startOffset;
        long bytesRead = 0;
        int filled = 0;
        int scanned = 0;
        int lines = 0;
        int malformed = 0;

        void Flush()
        {
            if (batch.Count == 0)
            {
                return;
            }

            sink.Lines(batch, consumed);
            batch = [];
            batchBytes = 0;
        }

        try
        {
            while (true)
            {
                if (filled == buffer.Length)
                {
                    byte[] larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    Buffer.BlockCopy(buffer, 0, larger, 0, filled);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = larger;
                }

                int read = await stream.ReadAsync(buffer.AsMemory(filled), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                bytesRead += read;
                filled += read;
                int lineStart = 0;

                while (true)
                {
                    int found = buffer.AsSpan(scanned, filled - scanned).IndexOf((byte)'\n');
                    if (found < 0)
                    {
                        scanned = filled;
                        break;
                    }

                    int newline = scanned + found;
                    int length = newline - lineStart;
                    if (length > 0 && buffer[newline - 1] == (byte)'\r')
                    {
                        length--;
                    }

                    long lineOffset = bufferStart + lineStart;
                    consumed = bufferStart + newline + 1;

                    if (!buffer.AsSpan(lineStart, length).Trim(" \t"u8).IsEmpty)
                    {
                        TranscriptLine? line = TranscriptLine.TryParse(new ReadOnlyMemory<byte>(buffer, lineStart, length), lineOffset);
                        if (line is null)
                        {
                            Flush();
                            malformed++;
                            sink.Malformed(lineOffset, consumed);
                        }
                        else
                        {
                            batch.Add(line);
                            batchBytes += length;
                            lines++;
                        }
                    }

                    lineStart = newline + 1;
                    scanned = lineStart;

                    if (batch.Count >= MaxBatchLines || batchBytes >= MaxBatchBytes)
                    {
                        Flush();
                    }
                }

                if (lineStart > 0)
                {
                    Buffer.BlockCopy(buffer, lineStart, buffer, 0, filled - lineStart);
                    filled -= lineStart;
                    scanned -= lineStart;
                    bufferStart += lineStart;
                }
            }

            Flush();

            return new TranscriptReadOutcome(consumed, bytesRead, lines, malformed);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
