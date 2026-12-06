using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>The Method screen's diagrams, written as Mermaid from the method as read.</summary>
[TestFixture]
public class MethodDiagramsTests
{
    [Test]
    public void APipelineDiagram_PutsEachGateAfterItsStage_AndMarksWhatTheseusEnforces()
    {
        MethodPipeline feature = MethodFixtures.Repo().Pipelines.Single(pipeline => pipeline.Name == "feature");
        string diagram = new MethodDiagrams(new TheseusEnforcement()).Pipeline(feature);

        Assert.Multiple(() =>
        {
            Assert.That(diagram, Does.StartWith("flowchart TD"));
            Assert.That(diagram, Does.Contain("S1 --> G1{{\"The owner accepts: the owner approves<br/>spec.md<br/>Theseus enforces\"}}"));
            Assert.That(diagram, Does.Contain("G1 --> S2"));
            Assert.That(diagram, Does.Contain("S3 --> S4"));
        });
    }

    [Test]
    public void ALabel_EscapesAngleBracketsAndQuotes()
    {
        Assert.That(new MermaidText().Label("work/<slug>/ \"spec\""), Is.EqualTo("\"work/#lt;slug#gt;/ #quot;spec#quot;\""));
    }

    [Test]
    public void TheOverview_TiesTheHooksThatPutTheRulesIn_ToTheRules()
    {
        Assert.That(new MethodDiagrams(new TheseusEnforcement()).Overview(MethodFixtures.Repo()), Does.Contain("-. puts in every session .-> Rules"));
    }
}
