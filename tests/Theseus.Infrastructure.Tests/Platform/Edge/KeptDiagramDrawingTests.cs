using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Markdown;

namespace Theseus.Tests.Platform.Edge;

/// <summary>Drawings kept on disk, so a diagram is drawn once.</summary>
[TestFixture]
public class KeptDiagramDrawingTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private string _folder = null!;

    [SetUp]
    public void MakeFolder() => _folder = Path.Combine(Path.GetTempPath(), "theseus-kept-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void RemoveFolder()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Test]
    public async Task ADiagramDrawnOnce_IsShownFromItsKeptPicture_AndOnlyTheNewOneIsDrawn()
    {
        Counting inner = new();
        KeptDiagramDrawing kept = new(inner, _folder, "12.4.1");
        DiagramStyle style = new(DiagramTheme.Light, 1.5);
        await kept.DrawAsync(["flowchart TB\n  A --> B", "broken"], style, CancellationToken.None);

        IReadOnlyList<DiagramDrawing> again = await kept.DrawAsync(["flowchart TB\n  A --> B", "broken", "flowchart TB\n  C --> D"], style,
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(inner.Drawn, Is.EqualTo(new[] { "flowchart TB\n  A --> B", "broken", "flowchart TB\n  C --> D" }));
            Assert.That(again[0].Png, Is.EqualTo(Png));
            Assert.That(again[1].Error, Is.EqualTo("Parse error on line 1"));
        });
    }

    [Test]
    public void AnotherStyle_OrAnotherRelease_IsKeptApart()
    {
        KeptDiagramDrawing kept = new(new Counting(), _folder, "12.4.1");
        KeptDiagramDrawing newer = new(new Counting(), _folder, "12.5.0");
        const string text = "flowchart TB\n  A --> B";

        Assert.That(new[]
        {
            kept.KeyOf(text, new DiagramStyle(DiagramTheme.Light, 1)), kept.KeyOf(text, new DiagramStyle(DiagramTheme.Dark, 1)),
            kept.KeyOf(text, new DiagramStyle(DiagramTheme.Light, 1.5)), newer.KeyOf(text, new DiagramStyle(DiagramTheme.Light, 1)),
        }, Is.Unique);
    }

    private sealed class Counting : IDiagramDrawing
    {
        public List<string> Drawn { get; } = [];

        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation)
        {
            Drawn.AddRange(diagrams);

            return Task.FromResult<IReadOnlyList<DiagramDrawing>>([.. diagrams.Select(text => text == "broken"
                ? new DiagramDrawing { Error = "Parse error on line 1" }
                : new DiagramDrawing { Png = Png, Svg = "<svg/>", Width = 10, Height = 10 })]);
        }
    }
}
