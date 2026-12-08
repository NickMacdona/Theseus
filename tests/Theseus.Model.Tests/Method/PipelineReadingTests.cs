using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>The method's pipeline files, read into their stages and gates.</summary>
[TestFixture]
public class PipelineReadingTests
{
    [Test]
    public void TheFeaturePipeline_HasItsSevenStages_InOrder()
    {
        MethodPipeline feature = new PipelineReading().Read(MethodFixtures.RepoFile("method/pipelines/feature.yaml"));

        Assert.That(feature.Stages.Select(stage => stage.Id),
            Is.EqualTo(new[] { "research", "spec", "plan", "implement", "verify", "review", "compound" }));
    }

    [Test]
    public void TheFeatureSpec_IsTheOwnersGate_AndMayNeverBeSkipped()
    {
        PipelineStageText spec = new PipelineReading().Read(MethodFixtures.RepoFile("method/pipelines/feature.yaml")).Stages[1];

        Assert.Multiple(() =>
        {
            Assert.That(spec.Gate.IsHuman, Is.True);
            Assert.That(spec.Gate.Words, Is.EqualTo("The owner accepts"));
            Assert.That(spec.Gate.PassesWhen, Is.EqualTo("the owner approves spec.md"));
            Assert.That(spec.Skip, Is.EqualTo("never"));
        });
    }

    [Test]
    public void TheBugsRule_RunsOnlyWhenTheFixNeedsOne()
    {
        PipelineStageText rule = new PipelineReading().Read(MethodFixtures.RepoFile("method/pipelines/bug.yaml")).Stages
            .Single(stage => stage.Id == "rule");

        Assert.That(rule.When, Does.StartWith("the fix needs a rule"));
    }

    [Test]
    public void TheFreeformPipeline_HasOneStage_WithNoGate_AndItsDescription()
    {
        MethodPipeline freeform = new PipelineReading().Read(MethodFixtures.RepoFile("method/pipelines/freeform.yaml"));

        Assert.Multiple(() =>
        {
            Assert.That(freeform.Stages.Select(stage => stage.Id), Is.EqualTo(new[] { "work" }));
            Assert.That(freeform.Stages[0].Gate.IsGate, Is.False);
            Assert.That(freeform.Description, Does.StartWith("One stage with no gates."));
            Assert.That(freeform.Mode, Is.EqualTo("standalone"));
        });
    }

    [Test]
    public void APipelineWithNoName_IsRefused()
    {
        Assert.Throws<MethodFormatException>(() => new PipelineReading().Read(new MethodFile("method/pipelines/x.yaml", "stages:\n  - id: a\n")));
    }
}
