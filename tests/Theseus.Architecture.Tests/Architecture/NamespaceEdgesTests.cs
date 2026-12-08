namespace Theseus.Tests.Architecture;

/// <summary>
/// No namespace of Theseus.Model is in a dependency cycle. Today's references are an allow-list in NamespaceEdges.txt; a
/// new one that closes a cycle, or any new one from Domain, fails; and a reference that has gone must come off the list,
/// so the list only shrinks.
/// </summary>
public sealed class NamespaceEdgesTests
{
    private readonly SourceTree _source = new();

    [Test]
    public void NoNamespace_IsInACycle()
    {
        Assert.That(Core().InCycles(), Is.Empty, "Namespaces of Theseus.Model that refer to each other in a circle");
    }

    [Test]
    public void ANewReference_NeitherClosesACycle_NorLeavesDomain()
    {
        NamespaceGraph graph = Core();
        HashSet<NamespaceEdge> allowed = [.. AllowList()];
        List<string> refused = [];

        foreach (NamespaceEdge edge in graph.Edges.Where(edge => !allowed.Contains(edge)))
        {
            if (edge.From == "Domain")
            {
                refused.Add($"{edge}: Domain may not take on a new reference");
            }
            else if (NamespaceGraph.Reaches(edge.To, edge.From, graph.Edges))
            {
                refused.Add($"{edge}: closes a cycle, since {edge.To} already reaches {edge.From}");
            }
        }

        Assert.That(refused, Is.Empty, "New namespace references in Theseus.Model");
    }

    [Test]
    public void TheAllowList_NamesOnlyReferencesThatStillExist()
    {
        HashSet<NamespaceEdge> today = [.. Core().Edges];

        Assert.That(AllowList().Where(edge => !today.Contains(edge)).Select(edge => edge.ToString()), Is.Empty,
            "These references are gone: take them off NamespaceEdges.txt in the same commit, so the list only shrinks");
    }

    [Test]
    public void TheGraph_ReadsUsingsAndQualifiedNames()
    {
        IReadOnlyList<NamespaceEdge> edges = Core().Edges;

        Assert.Multiple(() =>
        {
            Assert.That(edges, Does.Contain(new NamespaceEdge("Projects", "Waits")), "Waits.CheckBlock, relative to Theseus.Model");
            Assert.That(edges, Does.Contain(new NamespaceEdge("Settings", "Layout")), "Layout.WindowPlacement");
            Assert.That(edges, Does.Not.Contain(new NamespaceEdge("Settings", "Settings")), "a namespace is not its own reference");
        });
    }

    [Test]
    public void TheGraph_FindsACycle_AndALeafOutsideIt()
    {
        NamespaceEdge[] edges = [new("A", "B"), new("B", "C"), new("C", "A"), new("C", "D")];

        Assert.Multiple(() =>
        {
            Assert.That(NamespaceGraph.Reaches("A", "C", edges), Is.True);
            Assert.That(NamespaceGraph.Reaches("D", "A", edges), Is.False);
        });
    }

    [Test, Explicit("Prints today's references, for writing the allow-list by hand.")]
    public void PrintTodaysReferences()
    {
        foreach (NamespaceEdge edge in Core().Edges)
        {
            TestContext.Out.WriteLine(edge);
        }
    }

    private NamespaceGraph Core() => new(_source.Core, "Theseus.Model");

    private IReadOnlyList<NamespaceEdge> AllowList() =>
    [
        .. File.ReadAllLines(Path.Combine(_source.TestProject("Theseus.Architecture.Tests"), "Architecture", "NamespaceEdges.txt"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(NamespaceEdge.Parse),
    ];
}
