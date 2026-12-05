using Theseus.Model.Markdown;

namespace Theseus.Model.Projects;

/// <summary>
/// Saves an overview report as <c>OVERVIEW.pdf</c> beside it: the same Markdown, with its diagrams drawn as vectors, printed
/// offline. A diagram that does not draw, or a machine that cannot draw any, shows the diagram's code and why.
/// </summary>
public sealed class OverviewPdf
{
    private static readonly DiagramStyle PrintStyle = new(DiagramTheme.Light, 1);
    private readonly IDiagramDrawing _drawing;
    private readonly IPdfPrinting _printing;
    private readonly OverviewHtml _html = new();

    /// <summary>Creates the saving over what draws the diagrams and what prints the page.</summary>
    public OverviewPdf(IDiagramDrawing drawing, IPdfPrinting printing)
    {
        _drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
        _printing = printing ?? throw new ArgumentNullException(nameof(printing));
    }

    /// <summary>Saves the PDF and returns its path.</summary>
    /// <exception cref="PdfPrintingUnavailableException">Nothing on this machine can print it.</exception>
    public async Task<string> SaveAsync(OverviewMade made, string title, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(made);

        List<string> diagrams = [.. MarkdownParser.Blocks(made.Markdown).Where(block => block.Kind == MarkdownBlockKind.Diagram).Select(block => block.Text)];
        IReadOnlyList<DiagramDrawing> drawings;

        try
        {
            drawings = await _drawing.DrawAsync(diagrams, PrintStyle, cancellation).ConfigureAwait(false);
        }
        catch (DiagramDrawingUnavailableException)
        {
            drawings = [];
        }

        await _printing.PrintAsync(_html.Page(title, made.Markdown, drawings), made.PdfPath, cancellation).ConfigureAwait(false);

        return made.PdfPath;
    }
}
