using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;
using static Theseus.Tests.Projects.Checks.CheckPasses;

namespace Theseus.Tests.Projects.Checks;

/// <summary>When a pass is in, the step is told to finish or what to fix, and paused after five passes that do not settle.</summary>
[TestFixture]
public class StepCheckEndTests
{
    private string _folder = null!;
    private FakeCheckCards _cards = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("theseus-step-check-end-").FullName;
        _cards = new FakeCheckCards();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    private CheckStepFacts Step => new("builder", "Build the login", "login", _folder, "nigel/theseus", string.Empty, DateTimeOffset.UnixEpoch);

    private CheckHistory Finish(IReadOnlyList<CheckFinding> findings, int failed = 0)
    {
        StepCheckRecords records = new StepCheckRecords(_folder);
        records.Begin();
        records.Review(Review(findings));
        records.Tests(TestRun(failed: failed));

        return new StepCheckEnd(_cards, folder => new StepCheckRecords(folder)).Run(Step);
    }

    [Test]
    public void ACleanPass_TellsTheStepToFinish_AndStartsItIfItStopped()
    {
        Finish([]);

        (string card, string text, bool start) = _cards.Told.Single();
        Assert.That(card, Is.EqualTo("builder"));
        Assert.That(text, Does.Contain("Review and tests passed on pass 1").And.Contain("report_back"));
        Assert.That(start, Is.True);
        Assert.That(_cards.Paused, Is.Empty);
    }

    [Test]
    public void APassWithFindings_TellsTheStepEachFinding_AndToAskForTheNextPass()
    {
        Finish([Finding("1.1", FindingKind.ClassSize, "Split ShellViewModel.")], failed: 2);

        string text = _cards.Told.Single().Text;
        Assert.That(text, Does.Contain("- 1.1 (ClassSize): Split ShellViewModel."));
        Assert.That(text, Does.Contain("- 2 of 410 tests failed"));
        Assert.That(text, Does.Contain("now_at(\"review\", ...) for pass 2"));
    }

    [Test]
    public void TheFifthPassWithoutSettling_PausesTheStep_NamingWhatItCannotGetPast()
    {
        for (int pass = 1; pass <= 5; pass++)
        {
            Finish([Finding($"{pass}.1", text: "Name the class for what it does.")]);
        }

        Assert.That(_cards.Paused.Single(), Is.EqualTo(("builder", "Review and tests did not converge after 5 passes: Name the class for what it does.")));
        Assert.That(_cards.Told[^1].Start, Is.False);
    }
}
