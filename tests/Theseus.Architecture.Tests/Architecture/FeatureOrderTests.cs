namespace Theseus.Tests.Architecture;

/// <summary>
/// A feature depends only on features below it in <c>docs/architecture.md</c>'s order, in every project. Today's
/// references that go the other way, or across one level, are in FeatureEdges.txt until wave 2 removes them; a new one
/// fails, and one that has gone must come off the list in the same commit.
/// </summary>
public sealed class FeatureOrderTests
{
    private readonly SourceTree _source = new();
    private readonly ArchitectureDocument _document;

    /// <summary>Reads the document once for the fixture.</summary>
    public FeatureOrderTests()
    {
        _document = new ArchitectureDocument(_source);
    }

    [Test]
    public void AFeature_DependsOnlyOnFeaturesBelowIt()
    {
        HashSet<string> allowed = [.. AllowList()];

        Assert.That(Upward().Where(edge => !allowed.Contains(edge)), Is.Empty,
            "A feature may depend only on features before it in docs/architecture.md; a lower one learns of a higher one through an event");
    }

    [Test]
    public void TheAllowList_NamesOnlyReferencesThatStillExist()
    {
        HashSet<string> today = [.. Upward()];

        Assert.That(AllowList().Where(edge => !today.Contains(edge)), Is.Empty,
            "These references are gone: take them off FeatureEdges.txt in the same commit, so the list only shrinks");
    }

    [Test, Explicit("Prints today's upward references, for writing the allow-list by hand.")]
    public void PrintTodaysUpwardReferences()
    {
        foreach (string edge in Upward())
        {
            TestContext.Out.WriteLine(edge);
        }
    }

    private IEnumerable<string> Upward()
    {
        foreach (string project in _source.Projects)
        {
            string name = Path.GetFileName(project);

            foreach (NamespaceEdge edge in new NamespaceGraph(project, name).Edges)
            {
                string from = edge.From.Split('.')[0];
                string to = edge.To.Split('.')[0];

                if (from != to && _document.Levels.TryGetValue(from, out int fromLevel)
                    && _document.Levels.TryGetValue(to, out int toLevel) && toLevel >= fromLevel)
                {
                    yield return $"{name["Theseus.".Length..]} | {from} -> {to}";
                }
            }
        }
    }

    private IEnumerable<string> AllowList() =>
        File.ReadAllLines(Path.Combine(_source.TestProject("Theseus.Architecture.Tests"), "Architecture", "FeatureEdges.txt"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));
}
