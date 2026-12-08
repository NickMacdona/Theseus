using Theseus.Model.Markdown;

namespace Theseus.Tests.Markdown;

/// <summary>Which diagrams in a document do not draw, and where.</summary>
[TestFixture]
public class DiagramCheckTests
{
    private const string Document = """
        # Report

        The flow:

        ```mermaid
        flowchart TB
          A --> B
        ```

        The broken one:

        ```mermaid
        flowchart TB
          A --> B
          B -->
        ```

        ```csharp
        int x = 1;
        ```
        """;

    [Test]
    public async Task ADiagramThatDoesNotDraw_IsNamed_ByItsLineAndTheLineWhereItBreaks()
    {
        DiagramCheck check = new(new BreaksOnTrailingArrow(), () => new DiagramStyle(DiagramTheme.Light, 1));

        IReadOnlyList<DiagramFault> faults = await check.FaultsInAsync(Document, CancellationToken.None);

        Assert.That(faults.Select(fault => fault.Sentence), Is.EqualTo(new[]
        {
            "The diagram at line 12 does not draw: line 15, an arrow with nothing after it (Parse error on line 4).",
        }));
    }

    [Test]
    public async Task ADocumentWithNoDiagrams_IsNotSentToBeDrawn()
    {
        BreaksOnTrailingArrow drawing = new();

        IReadOnlyList<DiagramFault> faults = await new DiagramCheck(drawing, () => new DiagramStyle(DiagramTheme.Light, 1))
            .FaultsInAsync("# Nothing\n\n```csharp\nint x = 1;\n```", CancellationToken.None);

        Assert.That((faults.Count, drawing.Batches), Is.EqualTo((0, 0)));
    }

    [Test]
    public void AMermaidFence_IsADiagramBlock_WithItsLanguageAndLine()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Blocks(Document);

        Assert.That(blocks.Where(block => block.Kind is MarkdownBlockKind.Diagram or MarkdownBlockKind.Code)
                .Select(block => (block.Kind, block.Language, block.Line)),
            Is.EqualTo(new[]
            {
                (MarkdownBlockKind.Diagram, "mermaid", 5), (MarkdownBlockKind.Diagram, "mermaid", 12), (MarkdownBlockKind.Code, "csharp", 18),
            }));
    }

    private sealed class BreaksOnTrailingArrow : IDiagramDrawing
    {
        public int Batches { get; private set; }

        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation)
        {
            Batches++;

            return Task.FromResult<IReadOnlyList<DiagramDrawing>>([.. diagrams.Select(text => text.TrimEnd().EndsWith("-->", StringComparison.Ordinal)
                ? new DiagramDrawing { Error = "Parse error on line 4:\n...\nExpecting 'AMP', got 'EOF'" }
                : new DiagramDrawing { Png = [1], Width = 10, Height = 10 })]);
        }
    }
}
