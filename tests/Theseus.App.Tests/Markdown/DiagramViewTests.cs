using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Theseus.App.Markdown;
using Theseus.Model.Markdown;
using Theseus.Tests.Windows;

namespace Theseus.Tests.Markdown;

/// <summary>A diagram in a Markdown document: drawn, shown as code with why, and named for a screen reader.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class DiagramViewTests
{
    private const string Document = "# Report\n\nHow a report reaches the user:\n\n```mermaid\nflowchart TB\n  A --> B\n```\n\n"
                                    + "And a broken one:\n\n```mermaid\nflowchart TB\n  A --> B\n  B -->\n```\n";

    [Test]
    public void AMermaidBlock_IsADiagram_NamedByTheSentenceBeforeIt_AndDrawn()
    {
        (DiagramView drawn, DiagramView _) = Shown(new Drawing());

        Assert.Multiple(() =>
        {
            Assert.That((drawn.IsResolved, drawn.HasPicture, drawn.StatusLine), Is.EqualTo((true, true, string.Empty)));
            Assert.That(AutomationProperties.GetName(drawn.Children.OfType<Image>().Single()), Is.EqualTo("How a report reaches the user:"));
            Assert.That(drawn.Children.OfType<StackPanel>().Single().Children.OfType<Button>().Select(button => button.Content),
                Is.EqualTo(new[] { "Show code", "Copy Mermaid" }));
        });
    }

    [Test]
    public void ADiagramThatDoesNotDraw_ShowsItsCode_WithWhyInPlainWords_AndTheParsersMessage()
    {
        (DiagramView _, DiagramView broken) = Shown(new Drawing());

        Assert.Multiple(() =>
        {
            Assert.That((broken.IsResolved, broken.HasPicture, broken.Line), Is.EqualTo((true, false, 12)));
            Assert.That(broken.StatusLine, Is.EqualTo("This diagram does not draw: line 3, an arrow with nothing after it."));
            Assert.That(broken.Children.OfType<TextBlock>().Select(block => block.Text), Has.Some.StartsWith("Parse error on line 4"));
        });
    }

    [Test]
    public void WithNothingToDrawThem_DiagramsAreShownAsCode_AndSaySo()
    {
        (DiagramView first, DiagramView _) = Shown(new Unavailable());

        Assert.That((first.IsResolved, first.HasPicture, first.StatusLine),
            Is.EqualTo((true, false, "This diagram is shown as code: Microsoft Edge is not installed.")));
    }

    private static (DiagramView Drawn, DiagramView Broken) Shown(IDiagramDrawing drawing)
    {
        FlowDocument document = MarkdownRenderer.Render(MarkdownParser.Blocks(Document));
        FlowDocumentScrollViewer viewer = new() { Document = document };
        viewer.Resources[DiagramPictures.ResourceKey] = new DiagramPictures(drawing, Dispatcher.CurrentDispatcher);
        Window window = DialogHost.Open(new Window { Content = viewer, Width = 700, Height = 600 });

        try
        {
            List<DiagramView> diagrams = [.. document.Blocks.OfType<BlockUIContainer>().Select(container => container.Child).OfType<DiagramView>()];

            for (int turn = 0; turn < 200 && !diagrams.All(diagram => diagram.IsResolved); turn++)
            {
                DialogHost.Pump();
                Thread.Sleep(5);
            }

            return (diagrams[0], diagrams[1]);
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class Drawing : IDiagramDrawing
    {
        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation) =>
            Task.FromResult<IReadOnlyList<DiagramDrawing>>([.. diagrams.Select(text => text.TrimEnd().EndsWith("-->", StringComparison.Ordinal)
                ? new DiagramDrawing { Error = "Parse error on line 4:\n...B -->\n---^\nExpecting 'AMP', got 'EOF'" }
                : new DiagramDrawing { Png = Png(), Svg = "<svg/>", Width = 40, Height = 20 })]);

        private static byte[] Png()
        {
            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8)));
            using MemoryStream stream = new();
            encoder.Save(stream);

            return stream.ToArray();
        }
    }

    private sealed class Unavailable : IDiagramDrawing
    {
        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation) =>
            throw new DiagramDrawingUnavailableException("Microsoft Edge is not installed.");
    }
}
