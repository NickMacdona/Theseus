using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>A method folder read whole: what is found, and what could not be read.</summary>
[TestFixture]
public class MethodReadingTests
{
    [Test]
    public void ThisRepositorysMethod_IsReadWithNoProblems()
    {
        MethodBook book = MethodFixtures.Repo();

        Assert.Multiple(() =>
        {
            Assert.That(book.Problems, Is.Empty);
            Assert.That(book.Version, Does.StartWith("method-v"));
            Assert.That(book.Pipelines.Select(pipeline => pipeline.Name), Is.EquivalentTo(new[] { "bug", "feature", "freeform" }));
            Assert.That(book.RuleGroups.Select(group => group.Title), Does.Contain("Coding rules"));
            Assert.That(book.Skills.Select(skill => skill.Name), Does.Contain("spec"));
            Assert.That(book.Hooks, Is.Not.Empty);
        });
    }

    [Test]
    public void AFileThatCannotBeRead_IsAProblemWithItsLine_AndTheRestIsStillRead()
    {
        MethodBook book = MethodFixtures.Of(
            new MethodFile("method/pipelines/broken.yaml", "name: broken\nstages:\n  - id: a\n    shown: [x\n"),
            new MethodFile("method/pipelines/one.yaml", "name: freeform\nstages:\n  - id: work\n"));

        Assert.Multiple(() =>
        {
            Assert.That(book.Problems.Single().Path, Is.EqualTo("method/pipelines/broken.yaml"));
            Assert.That(book.Problems.Single().Text, Is.EqualTo("This file could not be read: line 4, a list that opens with '[' and does not close."));
            Assert.That(book.Pipelines.Single().Name, Is.EqualTo("freeform"));
        });
    }

    [Test]
    public void ANewRulesFile_IsAGroupOfItsOwn_WithNoChangeToTheseus()
    {
        MethodBook book = MethodFixtures.Of(new MethodFile("method/naming.md", "# Naming\n\n## Names say what\n\nWhy: they are read.\n"));

        Assert.That(book.RuleGroups.Single().Rules.Single().Rule, Is.EqualTo("Names say what"));
    }
}
