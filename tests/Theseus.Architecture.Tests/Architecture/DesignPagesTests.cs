using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// The overview and the design pages describe the code as it is: every project and every feature is on them, and every
/// link between them leads to a page that exists.
/// </summary>
public sealed partial class DesignPagesTests
{
    private readonly SourceTree _source = new();

    [Test]
    public void TheOverview_NamesEverySourceProject()
    {
        string overview = File.ReadAllText(Path.Combine(_source.Root, "docs", "how-theseus-works.md"));

        string[] missing =
        [
            .. Directory.EnumerateDirectories(Path.Combine(_source.Root, "src"))
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(project => !overview.Contains(project["Theseus.".Length..], StringComparison.Ordinal)),
        ];

        Assert.That(missing, Is.Empty, "Add these projects to docs/how-theseus-works.md");
    }

    [Test]
    public void EveryFeature_IsDescribedOnADesignPage()
    {
        string pages = string.Join('\n', DesignPages().Select(File.ReadAllText));

        string[] missing =
        [
            .. new ArchitectureDocument(_source).Features
                .Where(feature => !Regex.IsMatch(pages, $@"\b{Regex.Escape(feature)}\b")),
        ];

        Assert.That(missing, Is.Empty, "Describe these features on a page in docs/design");
    }

    [Test]
    public void TheDesignIndex_ListsEveryDesignPage()
    {
        string index = File.ReadAllText(Path.Combine(_source.Root, "docs", "design", "index.md"));

        string[] missing =
        [
            .. DesignPages()
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(page => page != "index.md" && !index.Contains($"({page})", StringComparison.Ordinal)),
        ];

        Assert.That(missing, Is.Empty, "List these pages in docs/design/index.md");
    }

    [Test]
    public void EveryLinkBetweenTheDocsPages_LeadsToAPageThatExists()
    {
        List<string> broken = [];

        foreach (string page in Directory.EnumerateFiles(Path.Combine(_source.Root, "docs"), "*.md", SearchOption.AllDirectories))
        {
            string folder = Path.GetDirectoryName(page)!;

            foreach (Match link in RelativeLink().Matches(File.ReadAllText(page)))
            {
                string target = Path.GetFullPath(Path.Combine(folder, link.Groups["path"].Value.Replace('/', Path.DirectorySeparatorChar)));

                if (!File.Exists(target) && !Directory.Exists(target))
                {
                    broken.Add($"{Path.GetRelativePath(_source.Root, page)}: {link.Groups["path"].Value}");
                }
            }
        }

        Assert.That(broken, Is.Empty, "Fix or remove these links");
    }

    private IEnumerable<string> DesignPages() =>
        Directory.EnumerateFiles(Path.Combine(_source.Root, "docs", "design"), "*.md");

    [GeneratedRegex(@"\]\((?<path>(?!https?:|mailto:|#)[^)\s#]+?\.md)(#[^)]*)?\)")]
    private static partial Regex RelativeLink();
}
