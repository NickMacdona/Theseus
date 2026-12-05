using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>Where project.md's state and what Theseus sees disagree, the view says so in a sentence.</summary>
[TestFixture]
public class PlanWarningsTests
{
    private static ProjectObjective Objective(PlanState? state, params bool[] ticks) =>
        new("4.1", "Plan", [.. ticks.Select((ticked, index) => new ProjectCriterion($"C{index}", ticked, index + 1))], [], [], 1)
        {
            State = state,
        };

    private static ProjectPhase Phase(PlanState? state, params ProjectObjective[] objectives) =>
        new(4, "Easy to follow", string.Empty, objectives, 1) { State = state };

    [Test]
    public void AnObjectiveMarkedLater_ThatASessionWorksOn_IsWarned()
    {
        Assert.That(new PlanWarnings().Of(Objective(PlanState.Later, false), ["Theseus 4.1"]),
            Is.EqualTo(new[] { "project.md says Later, but Theseus 4.1 is working on it." }));
    }

    [Test]
    public void AnObjectiveMarkedDone_WithUntickedCriteria_IsWarned()
    {
        Assert.That(new PlanWarnings().Of(Objective(PlanState.Done, true, false, false), []),
            Is.EqualTo(new[] { "project.md says Done, but 2 of its 3 criteria are not ticked." }));
    }

    [Test]
    public void AnObjectiveWithEveryCriterionTicked_NotMarkedDone_IsWarned()
    {
        Assert.That(new PlanWarnings().Of(Objective(PlanState.UnderWay, true, true), []),
            Is.EqualTo(new[] { "Every criterion is ticked, but project.md says Under way, not Done." }));
    }

    [Test]
    public void AnObjectiveUnderWay_ThatASessionWorksOn_IsNotWarned()
    {
        Assert.That(new PlanWarnings().Of(Objective(PlanState.UnderWay, true, false), ["Theseus 4.1"]), Is.Empty);
    }

    [Test]
    public void AnObjectiveWithNoState_IsAskedForOne()
    {
        Assert.That(new PlanWarnings().Of(Objective(null, false), []).Single(), Does.StartWith("project.md gives this objective no state"));
    }

    [Test]
    public void APhaseMarkedDone_WithAnObjectiveNotDone_IsWarned()
    {
        ProjectPhase phase = Phase(PlanState.Done, Objective(PlanState.Done, true), Objective(PlanState.Next, false) with { Number = "4.2" });

        Assert.That(new PlanWarnings().Of(phase), Is.EqualTo(new[] { "project.md says Done, but objective 4.2 is not Done." }));
    }

    [Test]
    public void APhaseMarkedLater_WithAnObjectiveUnderWay_IsWarned()
    {
        ProjectPhase phase = Phase(PlanState.Later, Objective(PlanState.UnderWay, false), Objective(PlanState.UnderWay, false) with { Number = "4.2" });

        Assert.That(new PlanWarnings().Of(phase), Is.EqualTo(new[] { "project.md says Later, but objectives 4.1 and 4.2 are under way." }));
    }

    [Test]
    public void APhaseUnderWay_WithEveryObjectiveDone_IsWarned()
    {
        Assert.That(new PlanWarnings().Of(Phase(PlanState.UnderWay, Objective(PlanState.Done, true))),
            Is.EqualTo(new[] { "Every objective is Done, but project.md says Under way." }));
    }
}
