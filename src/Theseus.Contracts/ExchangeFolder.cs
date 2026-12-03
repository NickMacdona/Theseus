using System.Text;

namespace Theseus.Contracts;

/// <summary>
/// A folder of exchange files between processes that may run at the same moment. A file is created whole under a name
/// no other writer can choose, so nobody ever reads half of one or overwrites another's.
/// </summary>
public sealed class ExchangeFolder
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Over a folder, which is created when first written to.</summary>
    public ExchangeFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = path;
    }

    /// <summary>The folder.</summary>
    public string Path { get; }

    /// <summary>
    /// Creates a new file holding <paramref name="text"/>, named so that the files of one folder sort in the order they
    /// were created; its name, or null when it could not be written.
    /// </summary>
    public string? Create(string text, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(text);

        string name = $"{now.UtcTicks:D19}-{Guid.NewGuid():N}.json";
        string staged = System.IO.Path.Combine(Path, $".{name}.tmp");

        try
        {
            Directory.CreateDirectory(Path);

            try
            {
                File.WriteAllText(staged, text, Encoding);
            }
            catch (DirectoryNotFoundException)
            {
                // A reader removed the folder as it emptied, between creating it and writing.
                Directory.CreateDirectory(Path);
                File.WriteAllText(staged, text, Encoding);
            }

            File.Move(staged, System.IO.Path.Combine(Path, name), overwrite: false);

            return name;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(staged);

            return null;
        }
    }

    /// <summary>The names of the files waiting, oldest first; none when the folder cannot be read.</summary>
    public IReadOnlyList<string> Names()
    {
        try
        {
            return Directory.Exists(Path)
                ? [.. Directory.EnumerateFiles(Path, "*.json").Select(System.IO.Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The names of the folders inside this one; none when it cannot be read.</summary>
    public IReadOnlyList<string> Folders()
    {
        try
        {
            return Directory.Exists(Path)
                ? [.. Directory.EnumerateDirectories(Path).Select(System.IO.Path.GetFileName).OfType<string>()]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>A file's text, or null when it has gone or cannot be read.</summary>
    public string? Read(string name)
    {
        try
        {
            return File.ReadAllText(System.IO.Path.Combine(Path, name));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Removes a file that has been acted on, and the folder once it is empty.</summary>
    public void Remove(string name)
    {
        TryDelete(System.IO.Path.Combine(Path, name));

        try
        {
            if (Directory.Exists(Path) && !Directory.EnumerateFileSystemEntries(Path).Any())
            {
                Directory.Delete(Path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Another writer has just created a file in it; it stays.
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
        }
    }
}
