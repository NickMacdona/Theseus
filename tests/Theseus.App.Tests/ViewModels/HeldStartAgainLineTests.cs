using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A stalled pass whose card or project is held says so on its Waits line: Start again is off, with the hold and what
/// lifts it in its place, and Clear the pass still works.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class HeldStartAgainLineTests
{
    private const string Held = "Bug fixing is stopped: let it run by starting it, then Start again.";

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

    [Test]
    public void AHeldCardsStartAgain_IsOff_AndSaysTheHold()
    {
        WaitAnswerViewModel startAgain = Line(Held).Answers.Single(answer => answer.Label == "Start again");

        Assert.Multiple(() =>
        {
            Assert.That(startAgain.Command.CanExecute(null), Is.False);
            Assert.That(startAgain.Then, Is.EqualTo(Held));
        });
    }

    [Test]
    public void AHeldCardsClearThePass_StillWorks() =>
        Assert.That(Line(Held).Answers.Single(answer => answer.Label == "Clear the pass").Command.CanExecute(null), Is.True);

    [Test]
    public void ACardNothingHolds_CanBeStartedAgain() =>
        Assert.That(Line(null).Answers.Single(answer => answer.Label == "Start again").Command.CanExecute(null), Is.True);

    private WaitItemViewModel Line(string? hold)
    {
        StalledChecks stalled = new StalledChecks(_ => { }, _ => hold, _ => null, new StepCheckRecordBook(), _ => null, new NoLog(), () => { });
        ProjectViewModel view = _views.BuildYourMarket(actions: _views.Actions with { StalledChecks = stalled }, otherWaits: pieces =>
        [
            new WaitItem(WaitKind.ChecksStalled, "Its pass is not running.", [pieces.First(piece => piece.IsCurrentPiece).Name])
            {
                CardKey = "bug-fixing", Subject = "Bug fixing",
            },
        ]);

        return view.Waits.Single(line => line.Item.Kind == WaitKind.ChecksStalled);
    }

    private sealed class NoLog : ICheckLog
    {
        public void Did(string builder, string what)
        {
        }

        public void Failed(string builder, Exception exception)
        {
        }
    }
}
