namespace Theseus.Model.Markdown;

/// <summary>Draws Mermaid diagrams to pictures, offline, in a process of their own.</summary>
public interface IDiagramDrawing
{
    /// <summary>One drawing for each diagram's text, in order; a diagram that does not draw gives the parser's message.</summary>
    /// <exception cref="DiagramDrawingUnavailableException">Nothing on this machine can draw them.</exception>
    Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation);
}
