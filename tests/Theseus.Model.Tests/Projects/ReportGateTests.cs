using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// The user is asked only at an objective's finished report; a report between its steps is Theseus's to accept once that
/// step's review and tests have converged.
/// </summary>
[TestFixture]
public class ReportGateTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private readonly ReportGate _gate = new();

    private static ProjectObjective Objective(params string[] steps) =>
        new("4.3", "Reports are read", [], [PipelineKind.Feature],
            [.. steps.Select((step, index) => new ProjectWorkstreamRow(step, step, "nigel/" + step, "Theseus", index + 1))], 1);

    private static Link Report(string from, DateTimeOffset? satisfied = null, LinkKind kind = LinkKind.ReportsBack) =>
        new($"lk-{from}", kind, from, "lead", Nine, "board", SatisfiedUtc: satisfied,
            LatestReport: new LinkReport(Nine, "session", $@"C:\work\{from}\REPORT.md", "Done.", "done"));

    [Test]
    public void AnObjectivesOnlyStep_ReportsItsFinishedReport_ToTheUser()
    {
        Link link = Report("build");

        Assert.That(_gate.Of(link, Objective("build"), [link], isCodingStep: true, checksConverged: true), Is.EqualTo(ReportGateKind.Owner));
    }

    [Test]
    public void AStepBeforeTheLast_WhoseChecksConverged_IsAcceptedByTheseus()
    {
        Link first = Report("first");

        Assert.That(_gate.Of(first, Objective("first", "second"), [first], isCodingStep: true, checksConverged: true),
            Is.EqualTo(ReportGateKind.Theseus));
    }

    [Test]
    public void AStepBeforeTheLast_StillBeingChecked_WaitsForItsChecks_AndAsksNobody()
    {
        Link first = Report("first");

        Assert.That(_gate.Of(first, Objective("first", "second"), [first], isCodingStep: true, checksConverged: false),
            Is.EqualTo(ReportGateKind.AfterChecks));
    }

    [Test]
    public void AStepWithNoChecks_BetweenSteps_IsAcceptedByTheseusAsItArrives()
    {
        Link first = Report("first");

        Assert.That(_gate.Of(first, Objective("first", "second"), [first], isCodingStep: false, checksConverged: false),
            Is.EqualTo(ReportGateKind.Theseus));
    }

    [Test]
    public void TheLastStepToReport_OnceEveryOtherStepWasAccepted_IsTheFinishedReport()
    {
        Link first = Report("first", satisfied: Nine);
        Link second = Report("second");

        Assert.That(_gate.Of(second, Objective("first", "second"), [first, second], isCodingStep: true, checksConverged: true),
            Is.EqualTo(ReportGateKind.Owner));
    }

    [Test]
    public void AStepNotYetLinked_OrWhoseAcceptedLinkWasRemoved_HoldsTheObjectiveOpen()
    {
        Link removed = Report("first", satisfied: Nine) with { RemovedUtc = Nine };
        Link second = Report("second");

        Assert.Multiple(() =>
        {
            Assert.That(_gate.IsFinished(second, Objective("first", "second"), [second]), Is.False, "first is not linked yet");
            Assert.That(_gate.IsFinished(second, Objective("first", "second"), [removed, second]), Is.False, "a removed link is not on the board");
            Assert.That(_gate.IsFinished(second, Objective("first", "second"), [Report("first", satisfied: Nine), second]), Is.True);
        });
    }

    [Test]
    public void AReportOutsideAnyObjective_OrAHandOver_IsTheUsers()
    {
        Link back = Report("loose");
        Link handOver = Report("first", kind: LinkKind.HandsOver);

        Assert.Multiple(() =>
        {
            Assert.That(_gate.Of(back, null, [back], isCodingStep: false, checksConverged: false), Is.EqualTo(ReportGateKind.Owner));
            Assert.That(_gate.Of(handOver, Objective("first", "second"), [handOver], isCodingStep: true, checksConverged: true),
                Is.EqualTo(ReportGateKind.Owner));
        });
    }
}
