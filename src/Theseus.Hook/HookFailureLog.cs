using System.Globalization;

namespace Theseus.Hook;

/// <summary>
/// The hook's record of its own failures. The hook must say nothing to a session when it fails, so without this a broken
/// install looks exactly like having nothing to say. It runs on every turn of every session, so it writes at most one
/// line per quiet period, judged by when the file last changed, and starts the file again once it grows past its cap.
/// Writing it never throws: a log that cannot be written is one more failure the session must not see.
/// </summary>
public sealed class HookFailureLog
{
    private const long Cap = 256 * 1024;

    private readonly string _path;
    private readonly TimeSpan _quiet;

    /// <summary>Creates the log over a file, writing at most one line per quiet period.</summary>
    public HookFailureLog(string path, TimeSpan quiet)
    {
        _path = path;
        _quiet = quiet;
    }

    /// <summary>Records a failure, in the line format of the application's own log, unless one was recorded lately.</summary>
    public void Record(Exception exception, string during, DateTimeOffset now)
    {
        try
        {
            FileInfo file = new(_path);

            if (file.Exists && now.UtcDateTime - file.LastWriteTimeUtc < _quiet)
            {
                return;
            }

            Directory.CreateDirectory(file.DirectoryName!);

            string line = string.Create(CultureInfo.InvariantCulture,
                $"[{now.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff}] [Warning] <Theseus.Hook> {during} failed: {exception.GetType().Name}: {OneLine(exception.Message)}{Environment.NewLine}");

            if (file.Exists && file.Length > Cap)
            {
                File.WriteAllText(_path, line);
            }
            else
            {
                File.AppendAllText(_path, line);
            }

            File.SetLastWriteTimeUtc(_path, now.UtcDateTime);
        }
        catch (Exception)
        {
        }
    }

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");
}
