using System.Buffers.Binary;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Markdown;

namespace Theseus.Tests.Platform.Edge;

/// <summary>Diagrams drawn by the Edge on this machine, offline, with Theseus's own copy of Mermaid.</summary>
[TestFixture]
[NonParallelizable]
public class EdgeDiagramDrawingTests
{
    private string _folder = null!;

    [SetUp]
    public void MakeFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "theseus-edge-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void RemoveFolder()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Test]
    public async Task OneBatch_DrawsEachKindOfDiagram_AndGivesTheParsersMessage_ForOneThatDoesNotDraw()
    {
        string edge = new EdgeExecutable().Find() ?? throw new InconclusiveException("Microsoft Edge is not installed here.");
        EdgeDiagramDrawing drawing = new(_folder, () => edge, TimeSpan.FromMinutes(2));

        IReadOnlyList<DiagramDrawing> drawn = await drawing.DrawAsync(
        [
            "flowchart TB\n  A[Written] --> B{Draws?}\n  B -- yes --> C[Picture]",
            "sequenceDiagram\n  participant S as Session\n  participant T as Theseus\n  S->>T: report_back",
            "stateDiagram-v2\n  [*] --> Written\n  Written --> Reported",
            "erDiagram\n  PROJECT ||--o{ OBJECTIVE : has",
            "flowchart TB\n  A --> B\n  B -->",
        ], new DiagramStyle(DiagramTheme.Dark, 2), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(drawn.Take(4).Select(each => each.IsDrawn), Is.All.True);
            Assert.That(PixelWidth(drawn[0].Png), Is.EqualTo((int)Math.Round(drawn[0].Width * 2)).Within(1), "drawn at the screen's scale");
            Assert.That(drawn[0].Svg, Does.StartWith("<svg").And.Not.Contain("foreignObject"));
            Assert.That(drawn[4].Error, Does.StartWith("Parse error on line"));
        });
    }

    [Test]
    public void WithNoEdge_ItSaysSo_InPlainWords()
    {
        EdgeDiagramDrawing drawing = new(_folder, () => null, TimeSpan.FromSeconds(5));

        DiagramDrawingUnavailableException? refused = Assert.ThrowsAsync<DiagramDrawingUnavailableException>(() =>
            drawing.DrawAsync(["flowchart TB\n  A --> B"], new DiagramStyle(DiagramTheme.Light, 1), CancellationToken.None));

        Assert.That(refused?.Message, Is.EqualTo("Microsoft Edge is not installed, so diagrams are shown as code."));
    }

    [Test]
    public void EdgeIsRun_WithNoNetwork_AndAThrowawayProfile()
    {
        IReadOnlyList<string> arguments = new EdgeDiagramDrawing(_folder, () => null, TimeSpan.FromSeconds(5))
            .ArgumentsFor(Path.Combine(_folder, "batch.html"), Path.Combine(_folder, "profiles", "one"));

        Assert.That(arguments, Is.SupersetOf(new[]
        {
            "--headless=new", "--disable-background-networking", "--disable-sync", "--host-resolver-rules=MAP * ~NOTFOUND",
            "--proxy-server=127.0.0.1:9", $"--user-data-dir={Path.Combine(_folder, "profiles", "one")}",
        }));
    }

    private static int PixelWidth(byte[] png) => (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
}
