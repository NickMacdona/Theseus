using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A step's Review and Tests cards are made whatever the board shows: under the archived view, or with a refresh deferred
/// behind another, a card just written is not on screen, and that must not stop the step's checks.
/// </summary>
[TestFixture]
public class BoardCheckCardsTests
{
    private static readonly CheckStepFacts Step = new("builder", "Login", "login", @"C:\home\work\login", "main", string.Empty,
        DateTimeOffset.UnixEpoch);

    private const string Brief = "Review and test the login.";

    [Test]
    public void ACheckCard_WrittenWhileTheBoardShowsArchivedCards_IsMadeAndSaved()
    {
        BoardFixture fixture = new BoardFixture().With("builder", column: "In progress", area: "Dev");
        fixture.Board.Refresh();
        fixture.Board.ShowArchived = true;

        string key = Cards(fixture, fixture.Board.Refresh).CardFor(Step, WorkstreamRole.Reviewer, [], Brief);

        Assert.That(fixture.Sidecars.Single(sidecar => sidecar.Key == key),
            Has.Property(nameof(WorkstreamSidecar.Role)).EqualTo(WorkstreamRole.Reviewer)
                .And.Property(nameof(WorkstreamSidecar.ChecksFor)).EqualTo("builder")
                .And.Property(nameof(WorkstreamSidecar.Column)).EqualTo("In progress"));
    }

    [Test]
    public void ACheckCard_WrittenWhileARefreshIsDeferred_IsMadeAndSaved()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();

        string key = Cards(fixture, refresh: () => { }).CardFor(Step, WorkstreamRole.Tester, [], Brief);

        Assert.That(fixture.Sidecars.Single(sidecar => sidecar.Key == key).ChecksFor, Is.EqualTo("builder"));
    }

    [Test]
    public void ACheckCard_AskedForTwiceWhileARefreshIsDeferred_IsMadeOnce()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();
        BoardCheckCards cards = Cards(fixture, refresh: () => { });

        string first = cards.CardFor(Step, WorkstreamRole.Tester, [], Brief);

        Assert.That(cards.CardFor(Step, WorkstreamRole.Tester, [], Brief), Is.EqualTo(first));
    }

    [Test]
    public void AStepsCheckCard_IsMadeOnce_EvenWhenTheBoardDoesNotShowIt()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();
        BoardCheckCards cards = Cards(fixture, fixture.Board.Refresh);
        string first = cards.CardFor(Step, WorkstreamRole.Reviewer, [], Brief);
        fixture.Board.ShowArchived = true;

        Assert.That(cards.CardFor(Step, WorkstreamRole.Reviewer, [], Brief), Is.EqualTo(first));
    }

    [Test]
    public void ACheckCard_ThroughTheRealPlanStore_IsStartedWithItsBrief()
    {
        BoardFixture fixture = OverRealPlans().With("builder");
        fixture.Board.Refresh();
        List<Workstream> started = [];
        BoardCheckCards cards = Cards(fixture, fixture.Board.Refresh, started);

        string key = cards.CardFor(Step, WorkstreamRole.Reviewer, [], "Review the login.");

        Assert.Multiple(() =>
        {
            Assert.That(cards.Start(key, "Review the login."), Is.Null);
            Assert.That(started.Select(workstream => (workstream.Key, workstream.Prompt)), Is.EqualTo(new[] { (key, "Review the login.") }));
            Assert.That(new PlanStore(_plans!.FullName).TryRead(key)?.Prompt, Is.EqualTo("Review the login."));
        });
    }

    [Test]
    public void ACheckCard_RunsWhereTheStepsBranchIsCheckedOut_NotInItsBuildersFolder()
    {
        BoardFixture fixture = OverRealPlans().With("builder", folder: @"C:\repos\app");
        fixture.Board.Refresh();
        CheckStepFacts step = Step with { Worktree = @"C:\work\login\app" };

        string key = Cards(fixture, fixture.Board.Refresh).CardFor(step, WorkstreamRole.Tester, [], Brief);

        Assert.That(new PlanStore(_plans!.FullName).TryRead(key), Has.Property(nameof(SessionPlan.Cwd)).EqualTo(@"C:\work\login\app")
            .And.Property(nameof(SessionPlan.AddDirs)).Contains(@"C:\repos\app"));
    }

    [Test]
    public void ACheckCardWhosePlanWasLeftWithoutAPrompt_IsPlannedAgainUnderItsOwnKey()
    {
        BoardFixture fixture = OverRealPlans().With("builder");
        string broken = WorkstreamKey.FromTitle("Review: Login");
        fixture.Plan(broken, new SessionPlan(2, "Review: Login", "#208DD7", @"C:\work", [], null, "2026-12-05T08:00:00", string.Empty));
        fixture.Board.Refresh();

        string key = Cards(fixture, fixture.Board.Refresh).CardFor(Step, WorkstreamRole.Reviewer, [], Brief);

        Assert.Multiple(() =>
        {
            Assert.That(key, Is.EqualTo(broken));
            Assert.That(new PlanStore(_plans!.FullName).TryRead(key)?.Prompt, Is.EqualTo(Brief));
            Assert.That(fixture.Board.Stored(key)?.ChecksFor, Is.EqualTo("builder"));
        });
    }

    [Test]
    public void APass_ThroughTheRealPlanStore_PlansAndStartsBothItsCards()
    {
        BoardFixture fixture = OverRealPlans().With("builder");
        fixture.Board.Refresh();
        List<Workstream> started = [];
        string records = Directory.CreateTempSubdirectory("theseus-check-records-").FullName;

        try
        {
            new StepCheckStart(Cards(fixture, fixture.Board.Refresh, started), folder => new StepCheckRecords(folder))
                .Run(Step with { RecordsFolder = records });

            Assert.Multiple(() =>
            {
                Assert.That(started.Select(workstream => workstream.Role), Is.EqualTo(new[] { WorkstreamRole.Reviewer, WorkstreamRole.Tester }));
                Assert.That(started.Select(workstream => new PlanStore(_plans!.FullName).TryRead(workstream.Key)?.Prompt),
                    Has.All.Not.Null.And.All.Not.Empty);
                Assert.That(new StepCheckRecords(records).Read().StalledBecause, Is.Null);
            });
        }
        finally
        {
            Directory.Delete(records, recursive: true);
        }
    }

    [Test]
    public void ACheckCardThatCannotBeStarted_SaysWhy()
    {
        BoardFixture fixture = OverRealPlans().With("builder");
        fixture.Board.Refresh();
        BoardCheckCards cards = new BoardCheckCards(fixture.Board, fixture.Plans, () => [], fixture.Board.Refresh, _ => false, _ => { },
            () => "Windows Terminal is not installed", (_, _, _) => { }, (_, _) => { }, () => DateTimeOffset.UnixEpoch);

        string key = cards.CardFor(Step, WorkstreamRole.Reviewer, [], Brief);

        Assert.That(cards.Start(key, Brief), Is.EqualTo("Windows Terminal is not installed"));
    }

    [Test]
    public void ACardNotOnTheBoard_IsNotStarted_AndSaysSo()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();

        Assert.That(Cards(fixture, fixture.Board.Refresh).Start("review-login", Brief), Is.EqualTo("review-login is not on the board"));
    }

    [TearDown]
    public void TearDown()
    {
        _plans?.Delete(recursive: true);
        _plans = null;
    }

    private DirectoryInfo? _plans;

    private BoardFixture OverRealPlans()
    {
        _plans = Directory.CreateTempSubdirectory("theseus-check-cards-");

        return new BoardFixture(plans: new PlanStore(_plans.FullName));
    }

    private static BoardCheckCards Cards(BoardFixture fixture, Action refresh, List<Workstream> started) =>
        new(fixture.Board, fixture.Plans, () => [], refresh, key => started.Any(workstream => workstream.Key == key), started.Add, () => null,
            (_, _, _) => { }, (_, _) => { }, () => DateTimeOffset.UnixEpoch);

    private static BoardCheckCards Cards(BoardFixture fixture, Action refresh) => Cards(fixture, refresh, []);
}
