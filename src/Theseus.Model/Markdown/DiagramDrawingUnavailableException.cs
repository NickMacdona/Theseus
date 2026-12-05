namespace Theseus.Model.Markdown;

/// <summary>Diagrams cannot be drawn on this machine now, and the message says why in plain words.</summary>
public sealed class DiagramDrawingUnavailableException : Exception
{
    /// <summary>Creates the exception.</summary>
    public DiagramDrawingUnavailableException()
    {
    }

    /// <summary>Creates the exception with why.</summary>
    public DiagramDrawingUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with why and its cause.</summary>
    public DiagramDrawingUnavailableException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
