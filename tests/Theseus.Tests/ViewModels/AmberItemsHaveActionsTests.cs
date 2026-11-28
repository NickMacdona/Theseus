using Theseus.App.ViewModels;
using Theseus.Core.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// Amber means "you can act on this now" (1.6b point 3c, Nigel 2026-11-27: "the amber banner above the project has a number
/// of items with no actions ... I can't do anything about them, so they are just noise"): every item in the band, an
/// objective's box or the no-piece box carries an answer that does something, and what asks nothing is said elsewhere.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class AmberItemsHaveActionsTests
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

    private IEnumerable<ProjectViewModel> Views()
    {
        yield return _views.Large();
        yield return _views.Theseus();
        yield return _views.BuildYourMarket();
        yield return _views.BuildYourMarket(otherWaits: _ =>
        [
            new WaitItem(WaitKind.ConfirmReport, "A check reported.", []),
            new WaitItem(WaitKind.CheckCannotRun, "No folder.", []),
            new WaitItem(WaitKind.ResetBreaker, "Paused.", []) { CardKey = "writer", Since = DateTimeOffset.UnixEpoch },
        ]);
    }

    [Test]
    public void EveryAmberItem_HasAnAnswerThatDoesSomething()
    {
        foreach (var view in Views())
        {
            IEnumerable<WaitItemViewModel> amber =
            [
                .. view.Waits, .. view.NoPieceWaits, .. view.AllObjectives.SelectMany(objective => objective.Waits),
            ];

            Assert.That(amber, Has.All.Matches<WaitItemViewModel>(line => line.Answers.Count > 0 && line.Answers.All(answer => answer.Command.CanExecute(null))),
                view.Title);
        }
    }

    [Test]
    public void AWaitNothingCanAnswer_IsNotShown_AndTheBandCountsOnlyWhatItShows()
    {
        var view = _views.BuildYourMarket(otherWaits: _ => [new WaitItem(WaitKind.ConfirmReport, "A check reported.", [])]);

        Assert.That(view.Waits.Select(line => line.Item.Kind), Has.No.Member(WaitKind.ConfirmReport), "a report with no card cannot be opened");
        Assert.That(view.WaitsHeading, Is.EqualTo($"◆ Waits for you ({view.Waits.Count})"));
    }

    [Test]
    public void AnAnswerOnItsWay_IsSaidUnderTheBand_NotInIt()
    {
        var view = _views.BuildYourMarket(underway: ["Checking one build…"]);

        Assert.That(view.Waits.Select(line => line.Item.Kind), Has.No.Member(WaitKind.Delivering));
        Assert.That(view.UnderwayText, Does.Contain("Checking one build"));
    }

    [Test]
    public void ACheckOnlyTheTestCaseWriterCanSettle_IsTheirs_NotCountedAsHis()
    {
        var routed = new WaitItem(WaitKind.CheckCannotRun, "No independent test case covers it yet.", [])
        {
            CardKey = "a-build",
            Subject = "Lead notes",
            RoutedTo = "the session that writes the independent test cases",
        };
        var view = _views.BuildYourMarket(otherWaits: _ => [routed]);

        Assert.That(view.Waits.Select(line => line.Item), Has.No.Member(routed));
        Assert.That(view.OtherWaits.Select(line => line.Item), Has.Member(routed));
        Assert.That(view.OthersText, Does.Contain("on the session that writes the independent test cases"));
    }
}
