using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.Tests.Projects;

/// <summary>
/// When the owner accepts a report, the criteria its Delivers line names are ticked with the report as their evidence;
/// nothing it does not name is ticked.
/// </summary>
[TestFixture]
public class TickDeliveredCriteriaTests
{
    private const string Table = "**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n";

    private static readonly string Plan = TestProjectsFolder.ProjectText("P", body:
        "## Phase 4: Easy (Under way)\n\n### Objective 4.1: Plan (Under way)\n- [ ] One.\n- [ ] Two.\n- [x] Three.\n      Evidence: earlier\n\n" + Table);

    private string _text = Plan;

    private string Write(string project, Func<string, string> edit) => _text = edit(_text);

    [Test]
    public void ADeliversLine_NamesCriteriaByObjectiveAndPlace()
    {
        DeliveredCriteria delivered = new DeliveredCriteria("# Report\n\n**Delivers:** 4.1.1, 4.1.3 and 4.10.2\n");

        Assert.That(delivered.Criteria, Is.EqualTo(new[] { new DeliveredCriterion("4.1", 1), new DeliveredCriterion("4.1", 3), new DeliveredCriterion("4.10", 2) }));
    }

    [Test]
    public void AReportWithNoDeliversLine_DeliversNothing()
    {
        Assert.That(new DeliveredCriteria("# Report\n\nIt built 4.1.1.\n").Criteria, Is.Empty);
    }

    [Test]
    public void AcceptingAReport_TicksWhatItNames_WithTheReportAsEvidence()
    {
        DeliveredTicks ticks = new TickDeliveredCriteria(Write).Accepted("p", "work/plan/REPORT.md", "Delivers: 4.1.1", new DateOnly(2026, 12, 4));
        ProjectObjective objective = ProjectFileReader.Read("p", _text).File!.Objectives[0];

        Assert.That(ticks.Ticked, Is.EqualTo(new[] { new DeliveredCriterion("4.1", 1) }));
        Assert.That(objective.Criteria.Select(criterion => criterion.IsTicked), Is.EqualTo(new[] { true, false, true }), "the second is not named");
        Assert.That(objective.Criteria[0].Evidence, Is.EqualTo("work/plan/REPORT.md, accepted 2026-12-04"));
    }

    [Test]
    public void ACriterionAlreadyTicked_KeepsItsEvidence_AndAnUnknownOneIsReportedNotTicked()
    {
        DeliveredTicks ticks = new TickDeliveredCriteria(Write).Accepted("p", "REPORT.md", "Delivers: 4.1.3, 4.1.9, 9.9.1", new DateOnly(2026, 12, 4));

        Assert.That(ticks.AlreadyTicked, Is.EqualTo(new[] { new DeliveredCriterion("4.1", 3) }));
        Assert.That(ticks.NotFound, Is.EqualTo(new[] { new DeliveredCriterion("4.1", 9), new DeliveredCriterion("9.9", 1) }));
        Assert.That(ProjectFileReader.Read("p", _text).File!.Objectives[0].Criteria[2].Evidence, Is.EqualTo("earlier"));
    }
}
