namespace Theseus.Model.Projects;

/// <summary>An overview report as written.</summary>
/// <param name="Path">Where OVERVIEW.md was written.</param>
/// <param name="Markdown">Its text.</param>
public sealed record OverviewMade(string Path, string Markdown)
{
    /// <summary>The folder in a project's home that holds its overview.</summary>
    public const string Folder = "overview";

    /// <summary>The report's file name.</summary>
    public const string FileName = "OVERVIEW.md";

    /// <summary>The PDF's file name.</summary>
    public const string PdfName = "OVERVIEW.pdf";

    /// <summary>Where the PDF of this report goes, beside it.</summary>
    public string PdfPath => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path) ?? string.Empty, PdfName);
}
