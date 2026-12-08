using Theseus.Model.Markdown;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>An overview's page for print carries its text, its diagrams as vector drawings, and no script.</summary>
[TestFixture]
public class OverviewHtmlTests
{
    private const string Markdown = "# Title & more\n\nSome **bold** text.\n\n```mermaid\nflowchart TB\n  A --> B\n```\n\n"
                                    + "```mermaid\nflowchart TB\n  A -->\n```\n\n| a | b |\n|---|---|\n| <x> | y |\n";

    private static DiagramDrawing Drawn(string id) => new()
    {
        Png = [1], Svg = $"<svg id=\"{id}\" xmlns=\"http://www.w3.org/2000/svg\"><style>#{id} .node{{fill:red}}</style><g id=\"{id}-flowchart-A\"/></svg>",
        Width = 10, Height = 10,
    };

    [Test]
    public void ADrawnDiagram_IsSetIntoThePage_WithIdsOfItsOwn()
    {
        string page = new OverviewHtml().Page("T", Markdown, [Drawn("diagram0"), new DiagramDrawing { Error = "Parse error" }]);

        Assert.That(page, Does.Contain("<figure><svg id=\"overview-diagram-0\""));
        Assert.That(page, Does.Contain("#overview-diagram-0 .node"));
        Assert.That(page, Does.Contain("id=\"overview-diagram-0-flowchart-A\""));
    }

    [Test]
    public void ADiagramThatDoesNotDraw_ShowsItsCodeAndWhy()
    {
        string page = new OverviewHtml().Page("T", Markdown, [Drawn("diagram0"), new DiagramDrawing { Error = "Parse error" }]);

        Assert.That(page, Does.Contain("<pre>flowchart TB\n  A --&gt;</pre><p class=\"broken\">This diagram does not draw: Parse error</p>"));
    }

    [Test]
    public void TheText_IsEncoded_AndThePageAllowsNoScript()
    {
        string page = new OverviewHtml().Page("T", Markdown, []);

        Assert.That(page, Does.Contain("<h1>Title &amp; more</h1>"));
        Assert.That(page, Does.Contain("<strong>bold</strong>"));
        Assert.That(page, Does.Contain("<td>&lt;x&gt;</td>"));
        Assert.That(page, Does.Contain("default-src 'none'"));
        Assert.That(page, Does.Not.Contain("<script"));
    }
}
