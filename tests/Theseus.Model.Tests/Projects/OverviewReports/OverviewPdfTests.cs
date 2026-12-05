using Theseus.Model.Markdown;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>Saving an overview as PDF draws its diagrams for print and prints the page beside the report.</summary>
[TestFixture]
public class OverviewPdfTests
{
    private sealed class Drawing(bool available) : IDiagramDrawing
    {
        public DiagramStyle? Style { get; private set; }

        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation)
        {
            Style = style;

            return available
                ? Task.FromResult<IReadOnlyList<DiagramDrawing>>([.. diagrams.Select(_ => new DiagramDrawing { Png = [1], Svg = "<svg id=\"diagram0\"></svg>" })])
                : throw new DiagramDrawingUnavailableException("Microsoft Edge is not installed.");
        }
    }

    private sealed class Printing : IPdfPrinting
    {
        public string Html { get; private set; } = string.Empty;

        public string Path { get; private set; } = string.Empty;

        public Task PrintAsync(string html, string pdfPath, CancellationToken cancellation)
        {
            Html = html;
            Path = pdfPath;

            return Task.CompletedTask;
        }
    }

    private static readonly OverviewMade Made = new(System.IO.Path.Combine("home", "overview", "OVERVIEW.md"), "# T\n\n```mermaid\nflowchart TB\n  A\n```\n");

    [Test]
    public async Task TheDiagrams_AreDrawnLightAtTheirOwnSize_AndThePdfGoesBesideTheReport()
    {
        Drawing drawing = new(available: true);
        Printing printing = new();

        string path = await new OverviewPdf(drawing, printing).SaveAsync(Made, "T", CancellationToken.None);

        Assert.That(drawing.Style, Is.EqualTo(new DiagramStyle(DiagramTheme.Light, 1)));
        Assert.That(path, Is.EqualTo(System.IO.Path.Combine("home", "overview", "OVERVIEW.pdf")));
        Assert.That(printing.Path, Is.EqualTo(path));
        Assert.That(printing.Html, Does.Contain("<svg id=\"overview-diagram-0\""));
    }

    [Test]
    public async Task WithNothingToDrawWith_TheDiagramsPrintAsCode()
    {
        Printing printing = new();

        await new OverviewPdf(new Drawing(available: false), printing).SaveAsync(Made, "T", CancellationToken.None);

        Assert.That(printing.Html, Does.Contain("This diagram does not draw"));
    }
}
