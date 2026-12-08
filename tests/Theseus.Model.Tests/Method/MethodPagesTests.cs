using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>The Method screen's pages, built from this repository's method.</summary>
[TestFixture]
public class MethodPagesTests
{
    private static IReadOnlyList<MethodPage> Pages => new MethodPages().Of(MethodFixtures.Repo());

    private static MethodPage Page(string id) => Pages.Single(page => page.Id == id);

    [Test]
    public void ThePages_OpenOnTheOverview_InTheOrderOfTheListOfParts()
    {
        List<string> parts = [.. Pages.Where(page => page.Depth == 0).Select(page => page.Id)];

        Assert.That(parts, Is.EqualTo(new[] { "overview", "what", "rules", "pipelines", "project-format", "skills", "templates", "hooks", "enforced" }));
    }

    [Test]
    public void TheOverview_DrawsEveryPipeline_AndLinksEveryPart()
    {
        string overview = Page("overview").Markdown;

        Assert.Multiple(() =>
        {
            Assert.That(overview, Does.Contain("```mermaid"));
            Assert.That(overview, Does.Contain("research → spec → plan"));
            Assert.That(overview, Does.Contain("Theseus enforces"));
            Assert.That(Pages.Where(page => page.Depth == 0 && page.Id != "overview").Select(page => page.Link), Has.All.Matches<string>(overview.Contains));
        });
    }

    [Test]
    public void ALinkBetweenMethodFiles_GoesToThatFilesPage()
    {
        Assert.That(Page("what").Markdown, Does.Contain("](theseus-method:project-format)"));
    }

    [Test]
    public void APipelinePage_DrawsItsStages_SaysItAgrees_AndListsEachStage()
    {
        string bug = Page("pipeline/bug").Markdown;

        Assert.Multiple(() =>
        {
            Assert.That(bug, Does.Contain("```mermaid"));
            Assert.That(bug, Does.Contain("Theseus runs the same stages as this file, naming some of them its own way on the board: reproduce is its research, rule is its spec, fix is its implement."));
            Assert.That(bug, Does.Contain("### 2. rule"));
            Assert.That(bug, Does.Contain("- Runs only when: the fix needs a rule"));
            Assert.That(bug, Does.Contain("[spec](theseus-method:skills)"));
        });
    }

    [Test]
    public void ARulesPage_GivesEachRuleItsReason_AndWhatItWasLearntFrom()
    {
        string rules = Page("rules/1").Markdown;

        Assert.Multiple(() =>
        {
            Assert.That(rules, Does.Contain("### Plain files, in the repo."));
            Assert.That(rules, Does.Contain("*Learnt from: stop-timing P1"));
        });
    }

    [Test]
    public void TheProjectFormat_ExplainsRounds()
    {
        Assert.That(Page("project-format").Markdown, Does.Contain("## Rounds"));
    }

    [Test]
    public void APipelineThatCannotBeRead_HasAPageSayingWhy()
    {
        IReadOnlyList<MethodPage> pages = new MethodPages().Of(MethodFixtures.Of(new MethodFile("method/pipelines/broken.yaml", "stages:\n")));

        Assert.That(pages.Single(page => page.Id == "pipeline/broken.yaml").Markdown, Does.Contain("This file could not be read: line 1"));
    }
}
