namespace Theseus.Model.Projects;

/// <summary>Reads an overview's records once each and remembers every file read, for its list of sources.</summary>
public sealed class OverviewReading
{
    private readonly IOverviewRecords _records;
    private readonly Dictionary<string, string?> _read = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the reading over the records.</summary>
    public OverviewReading(IOverviewRecords records) => _records = records ?? throw new ArgumentNullException(nameof(records));

    /// <summary>A file's text, read once; null when it cannot be read.</summary>
    public string? Read(string path)
    {
        if (!_read.TryGetValue(path, out string? text))
        {
            text = _records.ReadText(path);
            _read[path] = text;
        }

        return text;
    }

    /// <summary>The Markdown files directly in a folder.</summary>
    public IReadOnlyList<string> MarkdownFilesIn(string folder) => _records.MarkdownFilesIn(folder);

    /// <summary>Every file that was read, in the order first read.</summary>
    public IReadOnlyList<string> Sources => [.. _read.Where(pair => pair.Value is not null).Select(pair => pair.Key)];
}
