using System.Text.RegularExpressions;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Markdown;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Platform.Edge;

/// <summary>Every Mermaid diagram in the repository's docs draws, the way Theseus draws them: in Edge, offline.</summary>
[TestFixture]
[NonParallelizable]
public partial class DocsDiagramsTests
{
    private string _folder = null!;

    [SetUp]
    public void MakeFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "theseus-docs-diagrams-" + Guid.NewGuid().ToString("N"));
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
    public async Task EveryDiagramInTheDocs_Draws()
    {
        string edge = new EdgeExecutable().Find() ?? throw new InconclusiveException("Microsoft Edge is not installed here.");
        string docs = Path.Combine(new SourceTree().Root, "docs");
        List<(string Where, string Text)> diagrams = [];

        foreach (string page in Directory.EnumerateFiles(docs, "*.md", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(page).Replace("\r\n", "\n", StringComparison.Ordinal);

            foreach (Match fence in MermaidFence().Matches(text))
            {
                int line = text[..fence.Index].Count(each => each == '\n') + 1;
                diagrams.Add(($"{Path.GetRelativePath(docs, page)}:{line}", fence.Groups["body"].Value));
            }
        }

        EdgeDiagramDrawing drawing = new(_folder, () => edge, TimeSpan.FromMinutes(5));
        IReadOnlyList<DiagramDrawing> drawn = await drawing.DrawAsync([.. diagrams.Select(each => each.Text)],
            new DiagramStyle(DiagramTheme.Light, 1), CancellationToken.None);

        string[] failed = [.. diagrams.Zip(drawn).Where(pair => !pair.Second.IsDrawn).Select(pair => $"{pair.First.Where}: {pair.Second.Error}")];

        Assert.Multiple(() =>
        {
            Assert.That(diagrams, Is.Not.Empty);
            Assert.That(failed, Is.Empty, "Fix these diagrams; node plugin/scripts/diagrams.js <page> checks one page");
        });
    }

    [GeneratedRegex(@"^[ \t]*```[ \t]*mermaid[ \t]*\n(?<body>.*?)\n[ \t]*```", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex MermaidFence();
}
