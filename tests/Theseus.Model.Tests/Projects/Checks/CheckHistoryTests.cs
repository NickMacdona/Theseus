using Theseus.Model.Projects;
using static Theseus.Tests.Projects.Checks.CheckPasses;

namespace Theseus.Tests.Projects.Checks;

/// <summary>A step's passes of review and tests, read as its card and its Waits line say them.</summary>
[TestFixture]
public class CheckHistoryTests
{
    [Test]
    public void ThreePassesWhoseFindingsWereAllFixed_ReadAsTheSpecSaysOnTheCard()
    {
        CheckHistory history = new CheckHistory(
        [
            Pass(1, [Finding("1.1"), Finding("1.2"), Finding("1.3")], run: 4600, failed: 2),
            Pass(2, [Finding("2.1"), Finding("2.2"), Finding("2.3"), Finding("2.4")], ["1.1", "1.2", "1.3"], run: 4612, failed: 0),
            Pass(3, run: 4612),
        ]);

        Assert.That(history.Summary, Is.EqualTo("Review: 3 passes, 7 findings, all fixed · Tests: 4,612 run, 0 failed"));
        Assert.That(history.IsConverged, Is.True);
        Assert.That(history.Open, Is.Empty);
    }

    [Test]
    public void AFindingNoLaterPassSaysIsFixed_StaysOpen()
    {
        CheckHistory history = new CheckHistory([Pass(1, [Finding("1.1"), Finding("1.2")]), Pass(2, [Finding("2.1")], ["1.1"])]);

        Assert.That(history.Open.Select(finding => finding.Id), Is.EqualTo(new[] { "1.2", "2.1" }));
        Assert.That(history.Summary, Does.StartWith("Review: 2 passes, 3 findings, 2 open"));
    }

    [Test]
    public void APassWithFailingTests_IsNotClean_EvenWithNoFindings()
    {
        CheckHistory history = new CheckHistory([Pass(1, failed: 3, failures: "OneTest: expected 2\nmore")]);

        Assert.That(history.IsConverged, Is.False);
        Assert.That(history.Sticking, Is.EqualTo("3 tests still fail: OneTest: expected 2"));
    }

    [Test]
    public void AFailingHiddenScenario_IsWhatTheStepCannotGetPast_WhenTheReviewFoundNothing()
    {
        CheckHistory history = new CheckHistory([Pass(1, scenarios: [new ScenarioVerdict("login", false, "the page stays blank")])]);

        Assert.That(history.Sticking, Is.EqualTo("the hidden scenario login fails: the page stays blank"));
    }

    [Test]
    public void FivePassesWithoutConverging_GiveUp_NamingTheLastPassesFirstFinding()
    {
        CheckHistory history = new CheckHistory([.. Enumerable.Range(1, 5).Select(pass => Pass(pass, [Finding($"{pass}.1", text: "Split the class.")]))]);

        Assert.That(history.HasGivenUp, Is.True);
        Assert.That(history.Sticking, Is.EqualTo("Split the class."));
    }

    [Test]
    public void APassUnderWay_IsNotGivingUp_AndTheCardSaysItIsUnderWay()
    {
        CheckHistory history = new CheckHistory([.. Enumerable.Range(1, 5).Select(pass => Pass(pass, [Finding($"{pass}.1")]))], new PassInProgress(6));

        Assert.That(history.HasGivenUp, Is.False);
        Assert.That(history.Summary, Does.EndWith(" · pass 6 under way"));
    }

    [Test]
    public void AStepNeverChecked_SaysSo()
    {
        Assert.That(new CheckHistory([]).Summary, Is.EqualTo("No review or tests yet."));
    }
}
