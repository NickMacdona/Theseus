using Theseus.Model.Markdown;

namespace Theseus.Model.Projects;

/// <summary>
/// Collects the diagrams in a project's specs, reports, plans and briefs, each once, in the order found. A diagram is
/// never shortened: one that is cut is one that misleads.
/// </summary>
public sealed class DiagramCollection
{
    private readonly OverviewReading _records;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly List<CollectedDiagram> _found = [];

    /// <summary>Creates the collection over the records it reads.</summary>
    public DiagramCollection(OverviewReading records) => _records = records ?? throw new ArgumentNullException(nameof(records));

    /// <summary>Every diagram collected, in the order found.</summary>
    public IReadOnlyList<CollectedDiagram> Found => _found;

    /// <summary>Collects the diagrams in a file.</summary>
    public void From(string path)
    {
        if (_records.Read(path) is not { } text)
        {
            return;
        }

        string heading = string.Empty;

        foreach (MarkdownBlock block in MarkdownParser.Blocks(text))
        {
            if (block.Kind == MarkdownBlockKind.Heading)
            {
                heading = block.Text;
            }
            else if (block.Kind == MarkdownBlockKind.Diagram && _seen.Add(block.Text.Trim()))
            {
                _found.Add(new CollectedDiagram(path, heading, block.Text));
            }
        }
    }
}
