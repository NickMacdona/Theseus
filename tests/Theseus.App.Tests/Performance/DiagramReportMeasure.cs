using System.Windows.Media;
using System.Windows.Media.Imaging;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Markdown;

namespace Theseus.Tests.Performance;

/// <summary>
/// Opening a report with three diagrams already drawn: its text read into blocks, each diagram's kept picture found on
/// disk and made ready to show. Edge is not run: it runs once per diagram, and the budget is for every later opening.
/// </summary>
internal sealed class DiagramReportMeasure : IDisposable
{
    private static readonly DiagramStyle Style = new(DiagramTheme.Light, 1.5);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "theseus-diagram-budget-" + Guid.NewGuid().ToString("N"));
    private readonly KeptDiagramDrawing _kept;
    private readonly string _report;

    public DiagramReportMeasure()
    {
        string[] diagrams =
        [
            "flowchart TB\n  A[Written] --> B{Draws?}\n  B -- yes --> C[Picture]\n  B -- no --> D[Code and why]",
            "sequenceDiagram\n  participant S as Session\n  participant T as Theseus\n  S->>T: report_back\n  T-->>S: Reported",
            "stateDiagram-v2\n  [*] --> Written\n  Written --> Reported\n  Reported --> Accepted",
        ];
        _report = string.Join("\n\n", Enumerable.Range(0, 60).Select(index => $"Paragraph {index} of the report, with **bold** and `code`."))
                  + string.Concat(diagrams.Select(text => $"\n\nWhat it shows:\n\n```mermaid\n{text}\n```\n"));
        _kept = new KeptDiagramDrawing(new Pictures(), _folder, DiagramPage.MermaidVersion);
        _kept.DrawAsync(diagrams, Style, CancellationToken.None).GetAwaiter().GetResult();
    }

    public Measure Measure(string name) => new(name, Open);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private void Open()
    {
        List<string> diagrams = [.. MarkdownParser.Blocks(_report).Where(block => block.Kind == MarkdownBlockKind.Diagram).Select(block => block.Text)];

        foreach (DiagramDrawing drawing in _kept.DrawAsync(diagrams, Style, CancellationToken.None).GetAwaiter().GetResult())
        {
            BitmapImage picture = new();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(drawing.Png, writable: false);
            picture.EndInit();
            picture.Freeze();
        }
    }

    // Pictures the size Edge gives these diagrams at 150% scale.
    private sealed class Pictures : IDiagramDrawing
    {
        public Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation) =>
            Task.FromResult<IReadOnlyList<DiagramDrawing>>([.. diagrams.Select(_ => new DiagramDrawing
            {
                Png = Png(540, 620), Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"/>", Width = 360, Height = 414,
            })]);

        private static byte[] Png(int width, int height)
        {
            byte[] pixels = new byte[width * height * 4];

            for (int index = 0; index < pixels.Length; index++)
            {
                pixels[index] = (byte)(index / 4 % width % 40 == 0 || index / 4 / width % 50 == 0 ? 60 : 255);
            }

            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
            using MemoryStream stream = new();
            encoder.Save(stream);

            return stream.ToArray();
        }
    }
}
