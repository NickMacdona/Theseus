using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>The README's rules, each with its reason and what it was learnt from.</summary>
[TestFixture]
public class ReadmeRulesTests
{
    private static IReadOnlyList<RuleGroup> Groups => new ReadmeRules().Of(MethodFixtures.RepoFile("method/README.md"));

    [Test]
    public void TheReadme_HasItsThreeGroupsOfRules_InOrder()
    {
        Assert.That(Groups.Select(group => group.Title), Is.EqualTo(ReadmeRules.Sections));
    }

    [Test]
    public void ARule_IsItsBoldOpening_AndItsReasonTheRest()
    {
        MethodRule plain = Groups[0].Rules.Single(rule => rule.Rule.StartsWith("Plain files", StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That(plain.Rule, Is.EqualTo("Plain files, in the repo."));
            Assert.That(plain.Reason, Does.StartWith("Pipelines, projects and artefacts are text"));
            Assert.That(plain.LearntFrom, Is.Null);
        });
    }

    [Test]
    public void ARulesCitation_IsLearntFrom_AndNotPartOfItsReason()
    {
        MethodRule timed = Groups[0].Rules.Single(rule => rule.Rule.StartsWith("Stage times are measured", StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That(timed.LearntFrom, Does.StartWith("stop-timing P1"));
            Assert.That(timed.Reason, Does.Not.Contain("stop-timing"));
        });
    }

    [Test]
    public void TheLadder_HasItsThreeRungs_ThenTheFurtherRules_UnderTheirOwnLine()
    {
        RuleGroup ladder = Groups[2];

        Assert.Multiple(() =>
        {
            Assert.That(ladder.Rules.Take(3).Select(rule => rule.Rule),
                Is.EqualTo(new[] { "Owner-only: never decided by a session.", "Decide and record.", "Park." }));
            Assert.That(ladder.Rules[3].Preamble, Is.EqualTo("Further rules for unattended runs:"));
            Assert.That(ladder.Introduction, Does.Contain("goes down this ladder"));
        });
    }

    [Test]
    public void ARungsNestedList_StaysInItsReason()
    {
        Assert.That(Groups[2].Rules[0].Reason, Does.Contain("- Deleting anything"));
    }
}
