using System.Globalization;
using System.IO.Compression;
using Theseus.Model.Diagnostics;

namespace Theseus.Model.Persistence;

/// <summary>
/// Zipped copies of the data folder's state files, taken at every start-up once the board is up and before every update,
/// the newest fourteen kept, so any bad write can be undone from Options. A restore is applied at the next
/// start-up, before any store opens: a running Theseus would save over the files it restored.
/// </summary>
public sealed class DataSnapshots
{
    /// <summary>How many snapshots are kept.</summary>
    public const int Kept = 14;

    /// <summary>How long a snapshot may take before it is stopped: state files alone take well under a second.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(15);

    private const string Prefix = "theseus-";
    private const string StampFormat = "yyyyMMdd-HHmmss";
    private const string PendingName = "restore-pending.txt";

    // Installers, launcher copies, run output, logs and scratch worktrees are not state, and are most of the folder's size.
    private static readonly string[] Skipped = ["snapshots", "logs", "updates", "launcher", "runs", "scratch"];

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

    /// <summary>Whether a restore was asked for, to be applied at this start.</summary>
    public bool HasPendingRestore => File.Exists(PendingPath);

    /// <summary>
    /// Zips the data folder and drops the oldest beyond <see cref="Kept"/>; the zip, or null when it could not or was
    /// stopped by <paramref name="cancellation"/>, which leaves no zip behind.
    /// </summary>
    public string? Take(string why, CancellationToken cancellation = default) => Take(why, keep: null, cancellation);

    /// <summary>Takes a snapshot, stopped if it runs past <see cref="TimeLimit"/>; the zip, or null.</summary>
    public string? TakeInTime(string why)
    {
        using CancellationTokenSource limit = new CancellationTokenSource(TimeLimit);

        return Take(why, limit.Token);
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
    /// Restores the snapshot asked for, if any, so the data folder's state is exactly what the snapshot holds. A snapshot of
    /// the folder as it is comes first, so the restore can be undone too. What to tell the owner, or null when nothing was
    /// asked for. Call before any store opens.
    /// </summary>
    public string? ApplyPendingRestore()
    {
        if (new GuardedFile(PendingPath, "the snapshot to restore", StoreFailureMode.ReadOnly).Read() is not { Outcome: FileReadOutcome.Read, Text: { } text })
        {
            return null;
        }

        string zip = text.Trim();

        // Gone before anything changes, so a restore that fails is never repeated at every start.
        try
        {
            File.Delete(PendingPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Error(exception, "Could not remove {Path}, so the restore it asks for is not done", PendingPath);

            return $"The snapshot was not restored: {PendingPath} could not be removed ({exception.Message}).";
        }

        if (!File.Exists(zip))
        {
            return $"The snapshot to restore, {zip}, is no longer there, so nothing was restored.";
        }

        if (Take("restore", keep: zip, CancellationToken.None) is null)
        {
            return $"The snapshot {Path.GetFileName(zip)} was not restored: the folder as it is could not be kept first.";
        }

        string staging = Path.Combine(Folder, $"restoring-{Guid.NewGuid():N}");

        try
        {
            Extract(zip, staging);

            foreach (string file in StateFiles())
            {
                File.Delete(file);
            }

            foreach (string file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(_dataDirectory, Path.GetRelativePath(staging, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(file, target, overwrite: true);
            }

            TheseusLog.Information("Restored the data folder from {Zip}", zip);

            return $"Restored the data folder from the snapshot {Path.GetFileName(zip)}. The folder as it was just before is kept as a snapshot too.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TheseusLog.Error(exception, "Could not restore the data folder from {Zip}", zip);

            return $"The snapshot {Path.GetFileName(zip)} could not be restored ({exception.Message}). The folder as it was is in the newest snapshot.";
        }
        finally
        {
            TryDeleteFolder(staging);
        }
    }

    private string? Take(string why, string? keep, CancellationToken cancellation)
    {
        string? partial = null;

        try
        {
            Directory.CreateDirectory(Folder);
            string stamp = _now().ToString(StampFormat, CultureInfo.InvariantCulture);
            string zip = Path.Combine(Folder, $"{Prefix}{stamp}-{why}.zip");

            for (int suffix = 2; File.Exists(zip); suffix++)
            {
                zip = Path.Combine(Folder, $"{Prefix}{stamp}-{why}-{suffix}.zip");
            }

            partial = zip + ".partial";

            using (ZipArchive archive = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                foreach (string file in StateFiles())
                {
                    cancellation.ThrowIfCancellationRequested();
                    ZipArchiveEntry entry = archive.CreateEntry(Path.GetRelativePath(_dataDirectory, file).Replace('\\', '/'),
                        CompressionLevel.Fastest);
                    using FileStream source = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using Stream target = entry.Open();
                    source.CopyTo(target);
                }
            }

            File.Move(partial, zip);
            partial = null;
            Prune(keep);
            TheseusLog.Information("Took a snapshot of the data folder before {Why}: {Zip}", why, zip);

            return zip;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            TheseusLog.Warning("The snapshot of the data folder before {Why} ran past its time limit and was stopped", why);
            DropPartial(partial);

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TheseusLog.Error(exception, "Could not take a snapshot of the data folder before {Why}", why);
            DropPartial(partial);

            return null;
        }
    }

    private static void DropPartial(string? partial)
    {
        if (partial is not null)
        {
            TryDelete(partial);
        }
    }

    private void Extract(string zip, string staging)
    {
        string root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        using ZipArchive archive = ZipFile.OpenRead(zip);

        foreach (ZipArchiveEntry entry in archive.Entries.Where(entry => entry.Name.Length > 0))
        {
            string target = Path.GetFullPath(Path.Combine(staging, entry.FullName));

            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target);
        }
    }

    private IReadOnlyList<string> StateFiles() => [.. FilesUnder(_dataDirectory, isTop: true)];

    private static IEnumerable<string> FilesUnder(string folder, bool isTop)
    {
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            if (!file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(Path.GetFileName(file), PendingName, StringComparison.OrdinalIgnoreCase))
            {
                yield return file;
            }
        }

        foreach (string subfolder in Directory.EnumerateDirectories(folder))
        {
            if ((isTop && Skipped.Contains(Path.GetFileName(subfolder), StringComparer.OrdinalIgnoreCase)) || IsElsewhere(subfolder))
            {
                continue;
            }

            foreach (string file in FilesUnder(subfolder, isTop: false))
            {
                yield return file;
            }
        }
    }

    // A git repository or worktree is a copy of someone's code, and a link leads out of the folder: neither is state.
    private static bool IsElsewhere(string folder) =>
        Path.Exists(Path.Combine(folder, ".git")) || new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint);

    private void Prune(string? keep)
    {
        foreach (DataSnapshot old in List().Where(snapshot => !string.Equals(snapshot.Path, keep, StringComparison.OrdinalIgnoreCase)).Skip(Kept))
        {
            File.Delete(old.Path);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Could not remove {Path}", path);
        }
    }

    private static void TryDeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Could not remove {Path}", path);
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
