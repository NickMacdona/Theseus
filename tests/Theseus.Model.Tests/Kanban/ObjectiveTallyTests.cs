using Theseus.Model.Kanban;
using Theseus.Model.Projects;

namespace Theseus.Tests.Kanban;

/// <summary>Where a project's objectives stand, as its row on All projects says it (4.20 criterion 4).</summary>
[TestFixture]
public class ObjectiveTallyTests
{
    private static ProjectObjective Objective(string number, PlanState? state, bool ticked = false, string slug = "") =>
        new(number, $"Title {number}", [new ProjectCriterion("A criterion", ticked, 1)], [],
            slug.Length > 0 ? [new ProjectWorkstreamRow(slug, slug, $"nigel/{slug}", "Repo", 1)] : [], 1) { State = state };

    private static ProjectFile File(params ProjectObjective[] objectives) =>
        new("demo", "Demo", "method-v0.3", "nigel/demo", [new ProjectPhase(1, "One", string.Empty, objectives, 1)]);

    [Test]
    public void EachObjective_CountsByTheStateItsHeadingWrites_InPlanOrder()
    {
        ObjectiveTally tally = new ObjectiveTally(File(
            Objective("1.1", PlanState.Done, ticked: true),
            Objective("1.2", PlanState.UnderWay),
            Objective("1.3", PlanState.Next),
            Objective("1.4", PlanState.Later)), []);

        Assert.That(tally.States, Is.EqualTo(new[] { PlanState.Done, PlanState.UnderWay, PlanState.Next, PlanState.Later }));
        Assert.That(tally.Text, Is.EqualTo("Objectives 1 done · 1 under way · 1 next"));
        Assert.That(tally.ToolTip, Is.EqualTo("1 done, 1 under way, 1 next, 1 later"));
    }

    [Test]
    public void AnObjectiveWithNoState_IsDoneWhenEveryCriterionIsTicked_ElseNext()
    {
        ObjectiveTally tally = new ObjectiveTally(File(Objective("1.1", null, ticked: true), Objective("1.2", null)), []);

        Assert.That(tally.States, Is.EqualTo(new[] { PlanState.Done, PlanState.Next }));
    }

    [Test]
    public void AnObjectiveWaitsOnTheOwner_WhenAWaitNamesItOrOneOfItsPieces()
    {
        ObjectiveTally tally = new ObjectiveTally(File(
                Objective("1.1", PlanState.UnderWay, slug: "spec-piece"),
                Objective("1.2", PlanState.UnderWay),
                Objective("1.3", PlanState.Next)),
            [
                new WaitItem(WaitKind.AcceptSpec, "Accept its spec", ["spec-piece"]),
                new WaitItem(WaitKind.Answer, "Answer", []) { Objective = "1.2", Objectives = ["1.2"] },
                new WaitItem(WaitKind.Answer, "Another on the same", []) { Objective = "1.2", Objectives = ["1.2"] },
            ]);

        Assert.That(tally.WaitingOnOwner, Is.EqualTo(2));
        Assert.That(tally.Text, Does.EndWith("· 2 wait on you"));
    }

    [Test]
    public void TheObjectivesUnderWay_AreNamed_TwoAtMost()
    {
        ObjectiveTally tally = new ObjectiveTally(File(
            Objective("4.20", PlanState.UnderWay),
            Objective("4.21", PlanState.UnderWay),
            Objective("4.22", PlanState.UnderWay),
            Objective("4.23", PlanState.UnderWay)), []);

        Assert.That(tally.UnderWayText, Is.EqualTo("Under way: 4.20 Title 4.20, 4.21 Title 4.21 and 2 more"));
    }

    [Test]
    public void AProjectWithNoObjectives_SaysSo()
    {
        ObjectiveTally tally = new ObjectiveTally(File(), []);

        Assert.That((tally.Text, tally.UnderWayText), Is.EqualTo(("No objectives yet", string.Empty)));
    }
}
