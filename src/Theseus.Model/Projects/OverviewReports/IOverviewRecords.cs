namespace Theseus.Model.Projects;

/// <summary>The files an overview report reads from a project's home and its reports, and the files it writes there.</summary>
public interface IOverviewRecords
{
    /// <summary>A file's text, or null when it cannot be read.</summary>
    string? ReadText(string path);

    /// <summary>The full paths of the Markdown files directly in a folder, in name order; none when it is not there.</summary>
    IReadOnlyList<string> MarkdownFilesIn(string folder);

    /// <summary>Writes a file whole, making its folder first.</summary>
    void Write(string path, string text);

    /// <summary>Whether the folder sits in a git repository with a remote, so its records may leave the machine.</summary>
    bool HasRemote(string folder);
}
