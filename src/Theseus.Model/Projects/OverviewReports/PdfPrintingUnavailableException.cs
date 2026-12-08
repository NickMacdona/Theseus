namespace Theseus.Model.Projects;

/// <summary>Nothing on this machine could print the PDF; the message says why, in plain words.</summary>
public sealed class PdfPrintingUnavailableException : Exception
{
    /// <summary>Creates the exception with no reason.</summary>
    public PdfPrintingUnavailableException()
    {
    }

    /// <summary>Creates the exception with its reason.</summary>
    public PdfPrintingUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with its reason and its cause.</summary>
    public PdfPrintingUnavailableException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
