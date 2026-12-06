using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>A rules file of its own, such as the coding rules: a heading per rule, and its Why line the reason.</summary>
[TestFixture]
public class WhyRulesTests
{
    [Test]
    public void TheCodingRules_AreAGroup_TitledByTheFile()
    {
        RuleGroup group = new WhyRules().Of(MethodFixtures.RepoFile("method/coding-rules.md"));

        Assert.Multiple(() =>
        {
            Assert.That(group.Title, Is.EqualTo("Coding rules"));
            Assert.That(group.Introduction, Does.StartWith("The rules every change keeps"));
            Assert.That(group.Rules[0].Rule, Is.EqualTo("Naming and structure carry the meaning"));
            Assert.That(group.Rules[0].Reason, Does.StartWith("a name is read every time the code is"));
        });
    }

    [Test]
    public void ARuleWithNoWhyLine_KeepsItsText_AsItsReason()
    {
        RuleGroup group = new WhyRules().Of(new MethodFile("method/extra.md", "# Extra\n\n## Keep it short\n\nShort is read.\n"));

        Assert.That(group.Rules.Single().Reason, Is.EqualTo("Short is read."));
    }

    [Test]
    public void AFileWithNoTitle_IsTitledByItsName()
    {
        Assert.That(new WhyRules().Of(new MethodFile("method/review-rules.md", "## One\n\nWhy: because.\n")).Title, Is.EqualTo("Review rules"));
    }
}
