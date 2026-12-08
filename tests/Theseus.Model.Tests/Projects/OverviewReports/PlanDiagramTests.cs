using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>The plan at a glance is Mermaid drawn from the phases and the current phase's objectives.</summary>
[TestFixture]
public class PlanDiagramTests
{
    private static ProjectFile File()
    {
        ProjectObjective done = new("1.1", "Done \"one\"", [new ProjectCriterion("A.", true, 1)], [], [], 1) { State = PlanState.Done };
        ProjectObjective next = new("2.1", "Next <one>", [new ProjectCriterion("B.", false, 2)], [], [], 2) { State = PlanState.Next };
        ProjectObjective later = new("2.2", "After", [], [], [], 3);

        return new ProjectFile("p", "P", "method-v0.2", "owner/p",
            [new ProjectPhase(1, "First", "gate", [done], 1) { State = PlanState.Done }, new ProjectPhase(2, "Second", "gate", [next, later], 2)]);
    }

    [Test]
    public void ThePhases_RunTopToBottom_WithObjectivesMet()
    {
        string text = new PlanDiagram(File()).Phases();

        Assert.That(text, Does.StartWith("flowchart TB"));
        Assert.That(text, Does.Contain("P1[\"Phase 1: First<br/>Done, 1 of 1 objectives met\"]"));
        Assert.That(text, Does.Contain("P1 --> P2"));
    }

    [Test]
    public void TheCurrentPhasesObjectives_AreStacked_WithQuotesAndAnglesEscaped()
    {
        string text = new PlanDiagram(File()).CurrentObjectives();

        Assert.That(text, Does.Contain("O2_1[\"2.1 Next #lt;one#gt;<br/>Next, 0 of 1 criteria ticked\"]"));
        Assert.That(text, Does.Contain("O2_1 ~~~ O2_2"));
        Assert.That(text, Does.Not.Contain("Done #quot;one#quot;"), "a done phase's objectives are not drawn");
    }
}
