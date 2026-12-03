using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// Every owner action Theseus waits on is a line of Waits for you with its button, counted (Nigel, 2026-11-26: "I dont see
/// any acccept spec notifications in the ui", "no sign of notifications to restart the breakers"), and a search for a card
/// with no box of its own lights its line.
/// </summary>
[TestFixture]
public class OwnerActionLinesTests
{
    private TestProjectsFolder _folder = null!;
    private ProjectViews _views = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [TestCase("[to be chosen]", SessionLifecycle.NotStarted)]
    [TestCase("[to be chosen]", SessionLifecycle.Running)]
    [TestCase("freeform", SessionLifecycle.Idle)]
    [TestCase("feature", SessionLifecycle.Running)]
    public void AWaitingSpec_IsALine_WhoseAcceptSpecOpensTheSpec_AndIsCounted(string pipeline, SessionLifecycle lifecycle)
    {
        ProjectViewModel view = _views.One(pipeline, Files("spec.md", "plan.md", "implementation.md"), lifecycle);
        WaitItemViewModel line = view.Waits.Single(wait => wait.Item.Kind == WaitKind.AcceptSpec);

        line.Command!.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(line.Button, Is.EqualTo("Read the plan and decide…"));
            Assert.That(_views.Ran, Is.EqualTo(new[] { $"OpenSpec:{APiece}" }), "the plan opens, with Accept and Send back at its foot");
            Assert.That(view.Waits, Has.Count.GreaterThanOrEqualTo(1));
        });
    }

    [Test]
    public void AWaitingSpecsLine_AsksWhetherThePlanIsWhatHeWants_AndSaysWhatAcceptingDoes()
    {
        ProjectViewModel view = _views.One("feature", Files("spec.md", "plan.md", "implementation.md"), SessionLifecycle.Idle);
        WaitItemViewModel line = view.Waits.Single(wait => wait.Item.Kind == WaitKind.AcceptSpec);

        Assert.That(line.Question, Does.StartWith("Is the plan for ").And.EndWith(" what you want built?"));
        Assert.That(line.Answers.Single().Then, Does.Contain("Accepting it lets the work go on to be built"));
    }

    [Test]
    public void APausedCard_OffersLetItRunAgain_AndLeaveItPaused()
    {
        ProjectViewModel view = _views.BuildYourMarket(otherWaits: _ => [ResetLine() with { Since = DateTimeOffset.UnixEpoch }]);

        Assert.That(view.Waits.Single(wait => wait.Item.Kind == WaitKind.ResetBreaker).Answers.Select(answer => answer.Label),
            Is.EqualTo(new[] { "Let it run again", "Leave it paused" }));
    }

    [Test]
    public void AWritersResetBreakerLine_ResetsAndStartsThatCard()
    {
        List<string> ran = new List<string>();
        ProjectViewActions actions = _views.Actions with
        {
            ResetBreaker = key => ran.Add($"Reset:{key}"),
            ResetBreakerAndStart = key => ran.Add($"ResetAndStart:{key}"),
        };

        ProjectViewModel view = _views.BuildYourMarket(actions: actions, otherWaits: _ => [ResetLine()]);
        WaitItemViewModel shown = view.Waits.Single(wait => wait.Item.Kind == WaitKind.ResetBreaker);
        shown.Command!.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(shown.Button, Is.EqualTo("Let it run again"));
            Assert.That(ran, Is.EqualTo(new[] { "ResetAndStart:write-scenarios" }));
        });
    }

    [Test]
    public void ACardTheOwnerMade_HasResetBreakerOnly()
    {
        List<string> ran = new List<string>();
        ProjectViewActions actions = _views.Actions with
        {
            ResetBreaker = key => ran.Add($"Reset:{key}"),
            ResetBreakerAndStart = key => ran.Add($"ResetAndStart:{key}"),
        };

        ProjectViewModel view = _views.BuildYourMarket(actions: actions, otherWaits: _ => [ResetLine() with { AndStart = false, CardKey = "own" }]);
        WaitItemViewModel shown = view.Waits.Single(wait => wait.Item.Kind == WaitKind.ResetBreaker);
        shown.Command!.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(shown.Button, Is.EqualTo("Let it run again"));
            Assert.That(ran, Is.EqualTo(new[] { "Reset:own" }));
        });
    }

    [Test]
    public void ASearchFindingACardWithNoBox_LightsItsLineOfWaitsForYou()
    {
        ProjectViewModel view = _views.BuildYourMarket(otherWaits: _ => [ResetLine()]);

        view.ShowSearch(_ => false, key => key == "write-scenarios");

        Assert.Multiple(() =>
        {
            Assert.That(view.Waits.Single(wait => wait.Item.Kind == WaitKind.ResetBreaker).IsSearchHit, Is.True);
            Assert.That(view.Waits.Where(wait => wait.Item.Kind != WaitKind.ResetBreaker).Select(wait => wait.IsSearchHit), Has.None.True);
        });

        view.ShowSearch(null);

        Assert.That(view.Waits.Select(wait => wait.IsSearchHit), Has.None.True, "clearing the search clears the line");
    }

    private static WaitItem ResetLine() =>
        new(WaitKind.ResetBreaker, "Write scenarios for BYM MCP: Breaker tripped. Reset it from the card when fixed.", [])
        {
            CardKey = "write-scenarios",
            AndStart = true,
        };
}
