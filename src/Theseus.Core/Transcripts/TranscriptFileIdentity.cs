using System.Security.Cryptography;

namespace Theseus.Core.Transcripts;

/// <summary>
/// A cheap fingerprint of the bytes already consumed: the first and the last few hundred of them.
/// A file rewritten in place, or replaced by another, almost always changes one of the two, while
/// an append changes neither. A replacement that keeps both is not detected.
/// </summary>
internal static class TranscriptFileIdentity
{
    private const int Window = 512;

    /// <summary>The identity is null when the file no longer holds <paramref name="offset"/> bytes.</summary>
    public static async Task<(string? Identity, int BytesRead)> ComputeAsync(
        Func<string, Stream> openRead, string path, long offset, CancellationToken cancellationToken)
    {
        await using Stream stream = openRead(path);

        int headLength = (int)Math.Min(Window, offset);
        int tailLength = offset > Window ? (int)Math.Min(Window, offset - Window) : 0;
        byte[] bytes = new byte[headLength + tailLength];

        int head = await ReadAtAsync(stream, 0, bytes.AsMemory(0, headLength), cancellationToken);
        if (head < headLength)
        {
            return (null, head);
        }

        int tail = await ReadAtAsync(stream, offset - tailLength, bytes.AsMemory(headLength, tailLength), cancellationToken);
        if (tail < tailLength)
        {
            return (null, head + tail);
        }

        return (Convert.ToHexString(SHA256.HashData(bytes)), head + tail);
    }

    private static async Task<int> ReadAtAsync(
        Stream stream, long position, Memory<byte> destination, CancellationToken cancellationToken)
    {
        if (destination.IsEmpty)
        {
            return 0;
        }

        stream.Seek(position, SeekOrigin.Begin);
        int total = 0;
        while (total < destination.Length)
        {
            int read = await stream.ReadAsync(destination[total..], cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
