namespace Theseus.Model.Projects;

/// <summary>Prints a page of HTML to a PDF, offline.</summary>
public interface IPdfPrinting
{
    /// <summary>Prints the page to the PDF's path, replacing any file there.</summary>
    /// <exception cref="PdfPrintingUnavailableException">Nothing on this machine can print it.</exception>
    Task PrintAsync(string html, string pdfPath, CancellationToken cancellation);
}
