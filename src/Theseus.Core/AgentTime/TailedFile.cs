using System.Text;

namespace Theseus.Core.AgentTime;

/// <summary>
/// Reads the complete lines appended to a file since the last read. A trailing line without its
/// newline is left for the next read; a file that shrank is read again from its start.
/// </summary>
internal sealed class TailedFile(string path)
{
    private long _offset;

    public string Path => path;

    /// <returns>The new lines, and whether the file was read again from its start.</returns>
    public async Task<(IReadOnlyList<string> Lines, bool Restarted)> ReadNewAsync(CancellationToken cancellationToken)
    {
        FileInfo info = new(path);

        if (!info.Exists)
        {
            bool had = _offset > 0;
            _offset = 0;

            return ([], had);
        }

        bool restarted = info.Length < _offset;

        if (restarted)
        {
            _offset = 0;
        }

        if (info.Length == _offset)
        {
            return ([], restarted);
        }

        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        stream.Seek(_offset, SeekOrigin.Begin);

        byte[] bytes = new byte[stream.Length - _offset];
        int read = 0;

        while (read < bytes.Length)
        {
            int count = await stream.ReadAsync(bytes.AsMemory(read), cancellationToken).ConfigureAwait(false);

            if (count == 0)
            {
                break;
            }

            read += count;
        }

        int complete = read == 0 ? 0 : Array.LastIndexOf(bytes, (byte)'\n', read - 1) + 1;

        if (complete == 0)
        {
            return ([], restarted);
        }

        _offset += complete;

        string[] lines = Encoding.UTF8.GetString(bytes, 0, complete)
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        return (lines, restarted);
    }
}
