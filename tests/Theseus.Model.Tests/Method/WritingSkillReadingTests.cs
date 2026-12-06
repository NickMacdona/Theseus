using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>A writing skill's description and the stages it serves.</summary>
[TestFixture]
public class WritingSkillReadingTests
{
    [Test]
    public void TheSpecSkill_ServesTheSpecAndTheRule()
    {
        WritingSkill spec = new WritingSkillReading().Read(MethodFixtures.RepoFile("plugin/skills/spec/SKILL.md"));

        Assert.Multiple(() =>
        {
            Assert.That(spec.Name, Is.EqualTo("spec"));
            Assert.That(spec.Stages, Is.EqualTo(new[] { "spec", "rule" }));
            Assert.That(spec.Description, Does.StartWith("The spec stage of the feature pipeline"));
        });
    }

    [Test]
    public void TheResearchSkill_ServesResearch_ThoughItsStageFollowsAPath()
    {
        Assert.That(new WritingSkillReading().Read(MethodFixtures.RepoFile("plugin/skills/research/SKILL.md")).Stages,
            Is.EqualTo(new[] { "research" }));
    }

    [Test]
    public void ASkillWithNoFrontMatter_IsRefused()
    {
        Assert.Throws<MethodFormatException>(() => new WritingSkillReading().Read(new MethodFile("plugin/skills/x/SKILL.md", "# x\n")));
    }
}
