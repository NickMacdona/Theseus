using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.Tests.Projects;

/// <summary>
/// Accepting an objective's finished report ticks what it delivered, and marks the objective Done only when every criterion
/// is ticked.
/// </summary>
[TestFixture]
public class AcceptFinishedReportTests
{
    private const string Table = "**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n";

    private string _text = string.Empty;

    [SetUp]
    public void SetUp() => _text = TestProjectsFolder.ProjectText("P", body:
        "## Phase 1: Easy (Under way)\n\n### Objective 1.1: Plan (Under way)\n- [ ] One.\n- [ ] Two.\n\n" + Table);

    private string Write(string project, Func<string, string> edit) => _text = edit(_text);

    [Test]
    public void AcceptingTheFinishedReport_TicksWhatItDelivers_AndMarksTheObjectiveDone()
    {
        FinishedReportOutcome outcome = new AcceptFinishedReport(Write).Accepted("p", "1.1", "REPORT.md", "Delivers: 1.1.1, 1.1.2", new DateOnly(2026, 12, 4));
        ProjectObjective objective = ProjectFileReader.Read("p", _text).File!.Objectives[0];

        Assert.That(outcome.Ticks.Ticked, Has.Count.EqualTo(2));
        Assert.That(outcome.IsDone, Is.True);
        Assert.That(objective.State, Is.EqualTo(PlanState.Done));
        Assert.That(_text, Does.Contain("### Objective 1.1: Plan (Done)"));
    }

    [Test]
    public void AHeadingWithNoState_GainsDone_AndOneAlreadyDone_IsLeftAsItIs()
    {
        _text = _text.Replace("### Objective 1.1: Plan (Under way)", "### Objective 1.1: Plan", StringComparison.Ordinal);
        AcceptFinishedReport accept = new(Write);

        accept.Accepted("p", "1.1", "REPORT.md", "Delivers: 1.1.1, 1.1.2", new DateOnly(2026, 12, 4));
        string once = _text;
        accept.Accepted("p", "1.1", "REPORT.md", "Delivers: 1.1.1, 1.1.2", new DateOnly(2026, 12, 4));

        Assert.That(once, Does.Contain("### Objective 1.1: Plan (Done)"));
        Assert.That(_text, Is.EqualTo(once));
    }

    [Test]
    public void AReportThatNamesNoCriteria_TicksNothing_AndLeavesTheObjectiveUnderWay()
    {
        FinishedReportOutcome outcome = new AcceptFinishedReport(Write).Accepted("p", "1.1", "REPORT.md",
            "**Delivers:** the plan, read top to bottom", new DateOnly(2026, 12, 5));

        Assert.That(outcome.Ticks.Ticked, Is.Empty);
        Assert.That(outcome.IsDone, Is.False);
        Assert.That(outcome.NotTicked, Is.EqualTo(2));
        Assert.That(_text, Does.Contain("### Objective 1.1: Plan (Under way)"));
    }

    [Test]
    public void AReportThatLeavesACriterionUnticked_DoesNotMarkTheObjectiveDone()
    {
        FinishedReportOutcome outcome = new AcceptFinishedReport(Write).Accepted("p", "1.1", "REPORT.md", "Delivers: 1.1.1",
            new DateOnly(2026, 12, 5));

        Assert.That(outcome.Ticks.Ticked, Has.Count.EqualTo(1));
        Assert.That(outcome.NotTicked, Is.EqualTo(1));
        Assert.That(_text, Does.Contain("### Objective 1.1: Plan (Under way)"));
    }
}
