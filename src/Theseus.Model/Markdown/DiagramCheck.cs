namespace Theseus.Model.Markdown;

/// <summary>
/// Draws every diagram in a Markdown document and says which do not draw, so a session hears of a broken diagram before
/// the user reads it.
/// </summary>
public sealed class DiagramCheck
{
    private readonly IDiagramDrawing _drawing;
    private readonly Func<DiagramStyle> _style;
    private readonly DiagramErrorReading _reading = new();

    /// <summary>Creates the check.</summary>
    /// <param name="drawing">What draws the diagrams.</param>
    /// <param name="style">The style to draw in, so the pictures made are the ones the user's windows show.</param>
    public DiagramCheck(IDiagramDrawing drawing, Func<DiagramStyle> style)
    {
        _drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
        _style = style ?? throw new ArgumentNullException(nameof(style));
    }

    /// <summary>The diagrams in the document that do not draw, in order; none when every one draws or there are none.</summary>
    /// <exception cref="DiagramDrawingUnavailableException">Nothing on this machine can draw them.</exception>
    public async Task<IReadOnlyList<DiagramFault>> FaultsInAsync(string markdown, CancellationToken cancellation)
    {
        List<MarkdownBlock> diagrams = MarkdownParser.Blocks(markdown).Where(block => block.Kind == MarkdownBlockKind.Diagram).ToList();

        if (diagrams.Count == 0)
        {
            return [];
        }

        IReadOnlyList<DiagramDrawing> drawn = await _drawing.DrawAsync(diagrams.Select(block => block.Text).ToList(), _style(), cancellation)
            .ConfigureAwait(false);

        return diagrams.Zip(drawn)
            .Where(pair => !pair.Second.IsDrawn)
            .Select(pair => new DiagramFault(pair.First.Line, _reading.Read(pair.First.Text, pair.Second.Error ?? "The diagram gave no picture.")))
            .ToList();
    }
}
