using System.Globalization;
using System.IO.Compression;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Persistence;

/// <summary>
/// Zipped copies of the data folder, taken at start-up before anything is written and before every update, the newest
/// fourteen kept, so any bad write can be undone from Options (Nigel, 2026-12-01). A restore is applied at the next
/// start-up, before any store opens: a running Theseus would save over the files it restored.
/// </summary>
public sealed class DataSnapshots
{
    /// <summary>How many snapshots are kept.</summary>
    public const int Kept = 14;

    private const string Prefix = "theseus-";
    private const string StampFormat = "yyyyMMdd-HHmmss";
    private const string PendingName = "restore-pending.txt";

    // Installers, launcher copies, run output and logs are not state, and are most of the folder's size.
    private static readonly string[] Skipped = ["snapshots", "logs", "updates", "launcher", "runs"];

    private readonly string _dataDirectory;
    private readonly Func<DateTime> _now;

    /// <summary>Snapshots of a data folder, kept in its <c>snapshots</c> subfolder.</summary>
    public DataSnapshots(string dataDirectory, Func<DateTime>? now = null)
    {
        _dataDirectory = dataDirectory;
        _now = now ?? (() => DateTime.Now);
    }

    /// <summary>Where the snapshots are kept.</summary>
    public string Folder => Path.Combine(_dataDirectory, "snapshots");

    private string PendingPath => Path.Combine(_dataDirectory, PendingName);

    /// <summary>Zips the data folder and drops the oldest beyond <see cref="Kept"/>; the zip, or null when it could not.</summary>
    public string? Take(string why)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string zip = Path.Combine(Folder, $"{Prefix}{_now().ToString(StampFormat, CultureInfo.InvariantCulture)}-{why}.zip");

            for (int suffix = 2; File.Exists(zip); suffix++)
            {
                zip = Path.Combine(Folder, $"{Prefix}{_now().ToString(StampFormat, CultureInfo.InvariantCulture)}-{why}-{suffix}.zip");
            }

            using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (string file in StateFiles())
                {
                    ZipArchiveEntry entry = archive.CreateEntry(Path.GetRelativePath(_dataDirectory, file).Replace('\\', '/'));
                    using FileStream source = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using Stream target = entry.Open();
                    source.CopyTo(target);
                }
            }

            Prune();
            TheseusLog.Information("Took a snapshot of the data folder before {Why}: {Zip}", why, zip);

            return zip;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TheseusLog.Error(exception, "Could not take a snapshot of the data folder before {Why}", why);

            return null;
        }
    }

    /// <summary>Every snapshot kept, newest first.</summary>
    public IReadOnlyList<DataSnapshot> List()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        return [.. Directory.GetFiles(Folder, Prefix + "*.zip")
            .Select(Parse)
            .OfType<DataSnapshot>()
            .OrderByDescending(snapshot => snapshot.TakenLocal)
            .ThenByDescending(snapshot => snapshot.Path, StringComparer.Ordinal)];
    }

    /// <summary>Asks for a snapshot to be restored at the next start-up.</summary>
    public void RequestRestore(DataSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        AtomicFile.WriteAllText(PendingPath, snapshot.Path);
        TheseusLog.Information("Asked for {Zip} to be restored when Theseus next starts", snapshot.Path);
    }

    /// <summary>
    /// Restores the snapshot asked for, if any, first taking one of the folder as it is so the restore can be undone too.
    /// What to tell the owner, or null when nothing was asked for. Call before any store opens.
    /// </summary>
    public string? ApplyPendingRestore()
    {
        if (AtomicFile.Read(PendingPath) is not { Outcome: FileReadOutcome.Read, Text: { } text })
        {
            return null;
        }

        string zip = text.Trim();

        try
        {
            if (!File.Exists(zip))
            {
                return $"The snapshot to restore, {zip}, is no longer there, so nothing was restored.";
            }

            Take("restore");

            using (ZipArchive archive = ZipFile.OpenRead(zip))
            {
                string root = Path.GetFullPath(_dataDirectory) + Path.DirectorySeparatorChar;

                foreach (ZipArchiveEntry entry in archive.Entries.Where(entry => entry.Name.Length > 0))
                {
                    string target = Path.GetFullPath(Path.Combine(_dataDirectory, entry.FullName));

                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, overwrite: true);
                }
            }

            TheseusLog.Information("Restored the data folder from {Zip}", zip);

            return $"Restored the data folder from the snapshot {Path.GetFileName(zip)}. The folder as it was just before is kept as a snapshot too.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TheseusLog.Error(exception, "Could not restore the data folder from {Zip}", zip);

            return $"The snapshot {Path.GetFileName(zip)} could not be restored: {exception.Message}";
        }
        finally
        {
            File.Delete(PendingPath);
        }
    }

    private IEnumerable<string> StateFiles() =>
        Directory.EnumerateFiles(_dataDirectory, "*", SearchOption.AllDirectories)
            .Where(file => !Skipped.Contains(Path.GetRelativePath(_dataDirectory, file).Split(Path.DirectorySeparatorChar)[0],
                StringComparer.OrdinalIgnoreCase))
            .Where(file => !file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                           && !string.Equals(Path.GetFileName(file), PendingName, StringComparison.OrdinalIgnoreCase));

    private void Prune()
    {
        foreach (DataSnapshot old in List().Skip(Kept))
        {
            File.Delete(old.Path);
        }
    }

    private static DataSnapshot? Parse(string zip)
    {
        string name = Path.GetFileNameWithoutExtension(zip);

        if (name.Length < Prefix.Length + StampFormat.Length + 2
            || !DateTime.TryParseExact(name.Substring(Prefix.Length, StampFormat.Length), StampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime taken))
        {
            return null;
        }

        return new DataSnapshot(zip, taken, name[(Prefix.Length + StampFormat.Length + 1)..]);
    }
}
