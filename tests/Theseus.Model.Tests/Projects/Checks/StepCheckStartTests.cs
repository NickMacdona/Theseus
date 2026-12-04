using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;
using static Theseus.Tests.Projects.Checks.CheckPasses;

namespace Theseus.Tests.Projects.Checks;

/// <summary>When a coding step says it is ready, Theseus starts its review and tests itself, beneath it.</summary>
[TestFixture]
public class StepCheckStartTests
{
    private string _folder = null!;
    private FakeCheckCards _cards = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("theseus-step-check-start-").FullName;
        _cards = new FakeCheckCards();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    private CheckStepFacts Step(string holdout = "") =>
        new("builder", "Build the login", "login", _folder, "nigel/theseus", holdout, new DateTimeOffset(2026, 12, 4, 9, 30, 0, TimeSpan.Zero));

    private string Run(CheckStepFacts step, bool onlyIfNeverChecked = false) =>
        new StepCheckStart(_cards, folder => new StepCheckRecords(folder)).Run(step, onlyIfNeverChecked);

    [Test]
    public void AStepReady_StartsItsReviewAndItsTests_AsPassOne()
    {
        string said = Run(Step());

        Assert.That(said, Is.EqualTo("Started review and tests of Build the login, pass 1."));
        Assert.That(_cards.Started.Select(start => start.Key), Is.EqualTo(new[] { "review-card", "tests-card" }));
        Assert.That(new StepCheckRecords(_folder).Read().Current?.Pass, Is.EqualTo(1));
    }

    [Test]
    public void OnlyTheTestsCard_ReachesTheHoldout_SoTheReviewerNeverSeesTheHiddenScenarios()
    {
        Run(Step(@"C:\holdouts\p"));

        Assert.That(_cards.Made, Is.EqualTo(new[]
        {
            (WorkstreamRole.Reviewer, (IReadOnlyList<string>)[]),
            (WorkstreamRole.Tester, (IReadOnlyList<string>)[@"C:\holdouts\p"]),
        }).Using<(WorkstreamRole Role, IReadOnlyList<string> Reach)>((left, right) => left.Role == right.Role && left.Reach.SequenceEqual(right.Reach)));
        Assert.That(_cards.Started[0].Brief, Does.Not.Contain(@"C:\holdouts"));
        Assert.That(_cards.Started[1].Brief, Does.Contain(@"C:\holdouts\p\results\login-pass1-20261204-093000.md"));
    }

    [Test]
    public void APassUnderWay_WithBothCardsRunning_IsNotStartedTwice()
    {
        Run(Step());
        _cards.Started.Clear();
        _cards.Running.UnionWith(["review-card", "tests-card"]);

        Assert.That(Run(Step()), Is.EqualTo("Pass 1 of review and tests of Build the login is under way."));
        Assert.That(_cards.Started, Is.Empty);
    }

    [Test]
    public void AHalfAlreadyRecorded_IsNotRunAgain_AndTheOtherIsStartedWhenItsCardStopped()
    {
        Run(Step());
        new StepCheckRecords(_folder).Review(Review());
        _cards.Started.Clear();

        Run(Step());

        Assert.That(_cards.Started.Select(start => start.Key), Is.EqualTo(new[] { "tests-card" }));
    }

    [Test]
    public void TheNextPass_GivesTheReviewerTheFindingsStillOpen()
    {
        StepCheckRecords records = new StepCheckRecords(_folder);
        records.Begin();
        records.Review(Review([Finding("1.1", FindingKind.CommentDrift, "The comment says it retries; it does not.")]));
        records.Tests(TestRun());

        Run(Step());

        Assert.That(_cards.Started[0].Brief, Does.Contain("pass 2").And.Contain("- 1.1 (CommentDrift): The comment says it retries; it does not."));
    }

    [Test]
    public void AReportArriving_StartsNothing_ForAStepAlreadyChecked()
    {
        StepCheckRecords records = new StepCheckRecords(_folder);
        records.Begin();
        records.Review(Review());
        records.Tests(TestRun());

        Assert.That(Run(Step(), onlyIfNeverChecked: true), Is.EqualTo("Build the login has been checked already."));
        Assert.That(_cards.Started, Is.Empty);
    }
}
