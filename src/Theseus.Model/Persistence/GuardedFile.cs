using System.Globalization;
using Theseus.Model.Diagnostics;

namespace Theseus.Model.Persistence;

/// <summary>
/// The one way a store opens and saves its file. A file that is there but cannot be read is never taken for an empty one:
/// a copy is kept aside, the store opens in its stated <see cref="StoreFailureMode"/>, and the board is told, so the next
/// ordinary save cannot overwrite real data with nothing. Once unreadable, a file stays so until
/// Theseus restarts, which is how each of the owner's ways out takes effect.
/// </summary>
public sealed class GuardedFile
{
    private static readonly TimeSpan[] ReadRetryWaits = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250)];

    private readonly StoreHealth? _health;
    private readonly Lock _gate = new();
    private Func<string, bool>? _parses;

    /// <summary>Guards a store's file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="what">What it holds, as a sentence names it after "could not read": "the links".</param>
    /// <param name="mode">How the store opens when the file cannot be read.</param>
    /// <param name="health">Where problems are shown to the owner; the log alone when null.</param>
    public GuardedFile(string path, string what, StoreFailureMode mode, StoreHealth? health = null)
    {
        Path = path;
        What = what;
        Mode = mode;
        _health = health;
    }

    /// <summary>The file.</summary>
    public string Path { get; }

    /// <summary>What it holds, in plain words.</summary>
    public string What { get; }

    /// <summary>How the store opens when the file cannot be read.</summary>
    public StoreFailureMode Mode { get; }

    /// <summary>Whether the file was there but could not be read.</summary>
    public bool IsUnreadable { get; private set; }

    /// <summary>Whether saves are refused, so an unreadable file is left as it is.</summary>
    public bool RefusesWrites => IsUnreadable && Mode != StoreFailureMode.FailClosed;

    /// <summary>The copy of the unreadable file kept aside, when one could be made.</summary>
    public string? KeptAside { get; private set; }

    /// <summary>The version the last save replaced, which every save keeps.</summary>
    public string BackupPath => Path + ".bak";

    /// <summary>
    /// Reads the file, telling a missing file from one that could not be read. A file locked by another process is tried
    /// again briefly before it is called unreadable.
    /// </summary>
    public FileReading Read() => ReadAt(Path);

    /// <summary>
    /// Reads and parses the file. Null when there is no file yet, and null when it is unreadable: the store then opens
    /// in its failure mode, which <see cref="IsUnreadable"/> tells it to. Anything <paramref name="parse"/> throws, an
    /// empty file and a parse to null all count as unreadable.
    /// </summary>
    public T? Open<T>(Func<string, T?> parse) where T : class
    {
        ArgumentNullException.ThrowIfNull(parse);

        lock (_gate)
        {
            _parses = text => parse(text) is not null;

            if (IsUnreadable)
            {
                return null;
            }

            FileReading reading = Read();

            if (reading.Outcome == FileReadOutcome.Missing)
            {
                return null;
            }

            if (reading.Outcome == FileReadOutcome.Unreadable)
            {
                Unreadable(reading.Problem ?? "it could not be opened");

                return null;
            }

            if (string.IsNullOrWhiteSpace(reading.Text))
            {
                Unreadable("it is empty");

                return null;
            }

            try
            {
                if (parse(reading.Text) is { } parsed)
                {
                    return parsed;
                }

                Unreadable("it holds nothing");
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Unreadable(exception.Message);
            }

            return null;
        }
    }

    /// <summary>
    /// Saves the file whole; whether it was saved. A failed save is shown on the board; a refused one is what the board's
    /// notice for the unreadable file already says.
    /// </summary>
    public bool Write(string contents)
    {
        lock (_gate)
        {
            if (RefusesWrites)
            {
                TheseusLog.Warning("Did not save {Path}: it could not be read when Theseus started, so it is left as it is", Path);

                return false;
            }

            try
            {
                // The unreadable file is kept aside already; replacing it would rotate it over the last good backup.
                if (IsUnreadable && KeptAside is not null && File.Exists(Path))
                {
                    File.Delete(Path);
                }

                AtomicFile.WriteAllText(Path, contents);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                TheseusLog.Error(exception, "Could not save {Path}", Path);
                _health?.Report(new StoreProblem(this, StoreProblemKind.WriteFailed,
                    $"Theseus could not save {What} ({exception.Message.TrimEnd('.')}). Your change is still shown, and will be saved with the next change that works. Nothing to do unless this stays."));

                return false;
            }
        }

        _health?.Clear(this, StoreProblemKind.WriteFailed);

        return true;
    }

    /// <summary>Whether the backup left by the last good save is there and can be read.</summary>
    public bool HasUsableBackup
    {
        get
        {
            FileReading reading = ReadAt(BackupPath);

            if (reading.Outcome != FileReadOutcome.Read || string.IsNullOrWhiteSpace(reading.Text) || _parses is null)
            {
                return false;
            }

            try
            {
                return _parses(reading.Text);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Puts the backup in the unreadable file's place, keeping the unreadable one aside; why not, or null. It is read when
    /// Theseus next starts.
    /// </summary>
    public string? RestoreBackup()
    {
        if (!HasUsableBackup)
        {
            return $"There is no readable backup of {What}.";
        }

        try
        {
            KeepAside();
            File.Copy(BackupPath, Path, overwrite: true);
            TheseusLog.Information("Restored {Path} from its backup", Path);

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Error(exception, "Could not restore {Path} from its backup", Path);

            return $"{Capitalised(What)} could not be restored: {exception.Message}";
        }
    }

    /// <summary>
    /// Moves the unreadable file aside, so the store starts empty when Theseus next starts; why not, or null. The file is
    /// kept, never deleted.
    /// </summary>
    public string? StartEmpty()
    {
        try
        {
            if (File.Exists(Path))
            {
                File.Move(Path, AsideName("set-aside"));
            }

            TheseusLog.Information("Set {Path} aside, so it starts empty", Path);

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Error(exception, "Could not set {Path} aside", Path);

            return $"{Capitalised(What)} could not be set aside: {exception.Message}";
        }
    }

    private void Unreadable(string problem)
    {
        IsUnreadable = true;
        KeepAside();
        TheseusLog.Error(new IOException(problem), "{Path} is there but could not be read, so it is left as it is and a copy is kept at {Copy}",
            Path, KeptAside ?? "(no copy could be made)");

        string kept = KeptAside is null ? string.Empty : $" A copy is kept at {KeptAside}.";
        string state = Mode switch
        {
            StoreFailureMode.Defaults => "The defaults are in use, and changes to them are not saved until you choose what to do.",
            StoreFailureMode.FailClosed => "Every lock is held by \"unknown\" until you release it in Locks.",
            _ => "Nothing is shown from it, and nothing is saved over it, until you choose what to do.",
        };

        _health?.Report(new StoreProblem(this, StoreProblemKind.Unreadable,
            $"Theseus could not read {What} ({problem.TrimEnd('.')}). {state}{kept}"));
    }

    private void KeepAside()
    {
        if (KeptAside is not null || !File.Exists(Path))
        {
            return;
        }

        string aside = AsideName("unreadable");

        try
        {
            File.Copy(Path, aside);
            KeptAside = aside;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Could not keep a copy of {Path} aside", Path);
        }
    }

    private string AsideName(string why)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string name = $"{Path}.{why}-{stamp}";

        for (int suffix = 2; File.Exists(name); suffix++)
        {
            name = $"{Path}.{why}-{stamp}-{suffix}";
        }

        return name;
    }

    private static FileReading ReadAt(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using StreamReader reader = new(stream, detectEncodingFromByteOrderMarks: true);

                return new FileReading(FileReadOutcome.Read, reader.ReadToEnd(), null);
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

    private static string Capitalised(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
