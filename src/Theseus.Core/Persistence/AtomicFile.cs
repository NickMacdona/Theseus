using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Persistence;

/// <summary>
/// Writes a file in one step from a reader's point of view. Four sessions can write plans inside
/// the same minute, and a half-flushed file that another process reads is otherwise guaranteed.
/// </summary>
public static class AtomicFile
{
    private const int SharingViolation = 32;
    private const int LockViolation = 33;
    private const int AccessDenied = 5;
    private const int FileExists = 80;
    private const int AlreadyExists = 183;
    private const int UnableToRemoveReplaced = 1175;
    private const int UnableToMoveReplacement = 1176;
    private const int UnableToMoveReplacementBack = 1177;

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly ConcurrentDictionary<string, Lock> Writing = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan WriteRetryLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan[] ReadRetryWaits = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250)];

    /// <summary>The backup a write keeps of the version it replaced.</summary>
    public static string BackupOf(string path) => path + ".bak";

    /// <summary>
    /// Writes <paramref name="contents"/> to <paramref name="path"/>, replacing it wholesale, and keeps the version it
    /// replaced as <see cref="BackupOf"/>. The text is flushed to disk before it takes the file's place, so a crash leaves
    /// either the old version or the new one. Throws when it could not be written: a caller is always told.
    /// </summary>
    public static void WriteAllText(string path, string contents)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporary = Path.Combine(directory ?? string.Empty, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        string backup = BackupOf(path);

        // Two Replace calls on one file race between moving the old version to the backup and moving the new one in.
        lock (Writing.GetOrAdd(Path.GetFullPath(path), _ => new Lock()))
        {
            Replace(path, contents, temporary, backup);
        }
    }

    private static void Replace(string path, string contents, string temporary, string backup)
    {
        bool replacing = false;

        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.GetBytes(contents));
                stream.Flush(flushToDisk: true);
            }

            RetrySharing(() =>
            {
                if (File.Exists(path))
                {
                    replacing = true;
                    File.Replace(temporary, path, backup, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(temporary, path);
                }
            });
        }
        catch
        {
            TryDelete(temporary);

            // File.Replace can fail after moving the old version to the backup and before putting the new one in place.
            if (replacing && !File.Exists(path) && File.Exists(backup))
            {
                File.Copy(backup, path);
            }

            throw;
        }
    }

    /// <summary>
    /// Reads a stored file, telling a missing file from one that could not be read. A file locked by another process is
    /// tried again briefly before it is called unreadable.
    /// </summary>
    public static FileReading Read(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return new FileReading(FileReadOutcome.Read, ReadShared(path), null);
            }
            catch (FileNotFoundException)
            {
                return new FileReading(FileReadOutcome.Missing, null, null);
            }
            catch (DirectoryNotFoundException)
            {
                return new FileReading(FileReadOutcome.Missing, null, null);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt >= ReadRetryWaits.Length)
                {
                    return new FileReading(FileReadOutcome.Unreadable, null, exception.Message);
                }

                Thread.Sleep(ReadRetryWaits[attempt]);
            }
        }
    }

    /// <summary>
    /// Reads a file without blocking a concurrent writer, returning null if it is missing or locked. For logs and files
    /// other processes own; a store reads with <see cref="Read"/>, which tells the two apart.
    /// </summary>
    public static string? TryReadAllText(string path)
    {
        try
        {
            return ReadShared(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (IOException exception)
        {
            TheseusLog.Warning(exception, "Could not read {Path}, most likely because it is being written", path);

            return null;
        }
        catch (UnauthorizedAccessException exception)
        {
            TheseusLog.Warning(exception, "Not allowed to read {Path}", path);

            return null;
        }
    }

    private static string ReadShared(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding, detectEncodingFromByteOrderMarks: true);

        return reader.ReadToEnd();
    }

    private static void RetrySharing(Action write)
    {
        Stopwatch elapsed = Stopwatch.StartNew();

        while (true)
        {
            try
            {
                write();

                return;
            }
            catch (Exception exception) when (IsContention(exception) && elapsed.Elapsed < WriteRetryLimit)
            {
                Thread.Sleep(25);
            }
        }
    }

    private static bool IsContention(Exception exception) =>
        exception is UnauthorizedAccessException
        || (exception is IOException and not FileNotFoundException and not DirectoryNotFoundException
            && (exception.HResult & 0xFFFF) is SharingViolation or LockViolation or AccessDenied or FileExists or AlreadyExists
                or UnableToRemoveReplaced or UnableToMoveReplacement or UnableToMoveReplacementBack);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Could not remove the temporary file {Path}", path);
        }
    }
}
