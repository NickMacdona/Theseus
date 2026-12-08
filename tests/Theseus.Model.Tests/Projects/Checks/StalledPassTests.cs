using Theseus.Model.Domain;
using Theseus.Model.Projects;
using static Theseus.Tests.Projects.ClarityFixtures;

namespace Theseus.Tests.Projects.Checks;

/// <summary>
/// A pass of review and tests under way that nothing runs is said, in the step's box and in Waits for you, with Start
/// again and Clear the pass: a card that could not be made or started, or one missing or stopped without reporting.
/// </summary>
[TestFixture]
public class StalledPassTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void APassUnderWay_WhoseCardsWereNeverMade_IsStalled_AndWaitsForYou()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1)), []);

        Assert.Multiple(() =>
        {
            Assert.That(piece.Status.State, Is.EqualTo(StageNodeState.Stuck));
            Assert.That(piece.Status.WaitsForYou, Is.True);
            Assert.That(piece.Status.Text, Is.EqualTo("Review and tests could not start: pass 1 is not running, since its Review card was never made."));
        });
    }

    [Test]
    public void AStalledPass_ShowsInWaitsForYou_WithStartAgainAndClearThePass()
    {
        ProjectFileReading reading = WriteBym(_folder);
        List<PieceOfWork> pieces = [.. BymPieces(_folder, live: false)];
        int index = IndexOfChecked(pieces);
        pieces[index] = pieces[index] with { Checks = new CheckHistory([], new PassInProgress(1)), CheckCards = [] };

        WaitItem wait = ProjectOverview.For(reading.File!, pieces, [], [], 0).Waits.Single(each => each.Kind == WaitKind.ChecksStalled);

        Assert.Multiple(() =>
        {
            Assert.That(wait.CardKey, Is.EqualTo(pieces[index].CardKey));
            Assert.That(WaitQuestions.For(wait)!.Answers.Select(answer => answer.Label), Is.EqualTo(new[] { "Start again", "Clear the pass" }));
        });
    }

    [Test]
    public void APassMarkedStalled_SaysWhyItCouldNotStart()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1) { Stalled = "its review card could not be started: no terminal" }),
            [Card(WorkstreamRole.Reviewer, SessionLifecycle.NotStarted), Card(WorkstreamRole.Tester, SessionLifecycle.Running)]);

        Assert.That(piece.Status.Text, Does.EndWith("since its review card could not be started: no terminal."));
    }

    [Test]
    public void ACheckCardStoppedWithoutReporting_StallsThePass()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1)),
            [Card(WorkstreamRole.Reviewer, SessionLifecycle.Running), Card(WorkstreamRole.Tester, SessionLifecycle.Ended)]);

        Assert.That(piece.ChecksStalledBecause, Is.EqualTo("Tests: Login is not running"));
    }

    [Test]
    public void APassWhoseCardsRunOrAreStarting_IsNotStalled()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1)),
            [Card(WorkstreamRole.Reviewer, SessionLifecycle.Running), Card(WorkstreamRole.Tester, SessionLifecycle.NotStarted) with { IsStarting = true }]);

        Assert.Multiple(() =>
        {
            Assert.That(piece.ChecksStalledBecause, Is.Null);
            Assert.That(piece.Status.State, Is.EqualTo(StageNodeState.Checking));
        });
    }

    [Test]
    public void AHalfAlreadyReported_NeedsNoCard()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1, Review: CheckPasses.Review())),
            [Card(WorkstreamRole.Tester, SessionLifecycle.Running)]);

        Assert.That(piece.ChecksStalledBecause, Is.Null);
    }

    [Test]
    public void APassLeftOnAStepWhoseReportTheOwnerConfirmed_IsALeftover_NotStalled()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1)), []) with { IsReportConfirmed = true };

        Assert.Multiple(() =>
        {
            Assert.That(piece.HasLeftoverChecks, Is.True);
            Assert.That(piece.ChecksStalledBecause, Is.Null);
            Assert.That(piece.Status.State, Is.EqualTo(StageNodeState.Done));
            Assert.That(piece.Status.WaitsForYou, Is.False);
        });
    }

    [Test]
    public void ALeftoverPassOfAConfirmedStep_IsNotInWaitsForYou_NorSaidToBeUnderway()
    {
        ProjectFileReading reading = WriteBym(_folder);
        List<PieceOfWork> pieces = [.. BymPieces(_folder, live: false)];
        int index = IndexOfChecked(pieces);
        pieces[index] = pieces[index] with { Checks = new CheckHistory([], new PassInProgress(1)), CheckCards = [], IsReportConfirmed = true };

        Assert.Multiple(() =>
        {
            Assert.That(ProjectOverview.For(reading.File!, pieces, [], [], 0).Waits.Select(each => each.Kind), Has.No.Member(WaitKind.ChecksStalled));
            Assert.That(new ChecksUnderway(pieces).Lines, Is.Empty);
        });
    }

    [Test]
    public void APassLeftOnAPieceItsCardHasMovedOnFrom_IsALeftover_NotSaidToBeUnderway()
    {
        PieceOfWork piece = Checked(new CheckHistory([], new PassInProgress(1)), []) with { IsCurrentPiece = false };

        Assert.Multiple(() =>
        {
            Assert.That(piece.HasLeftoverChecks, Is.True);
            Assert.That(new ChecksUnderway([piece]).Lines, Is.Empty);
        });
    }

    [Test]
    public void APassUnderWayOnAnUnfinishedCurrentStep_IsNoLeftover() =>
        Assert.That(Checked(new CheckHistory([], new PassInProgress(1)), []).HasLeftoverChecks, Is.False);

    [Test]
    public void APassInAStoppedProject_IsHeld_NotStalled_AndSaysWhatItWaitsOn()
    {
        PieceOfWork piece = Held(Checked(new CheckHistory([], new PassInProgress(1)), []), StoppedProject);

        Assert.Multiple(() =>
        {
            Assert.That(piece.ChecksHeldBecause, Is.EqualTo(StoppedProject));
            Assert.That(piece.ChecksStalledBecause, Is.Null);
            Assert.That(piece.Status.WaitsForYou, Is.False);
            Assert.That(piece.Status.Text, Is.EqualTo($"Review and tests of pass 1 wait: {StoppedProject}"));
            Assert.That(new ChecksUnderway([piece]).Lines, Is.Empty);
        });
    }

    [Test]
    public void APassInAStoppedProject_IsNotAChecksStalledWait()
    {
        (ProjectFileReading reading, List<PieceOfWork> pieces) = WithPassUnderWay(StoppedProject);

        Assert.That(ProjectOverview.For(reading.File!, pieces, [], [], 0).Waits.Select(each => each.Kind), Has.No.Member(WaitKind.ChecksStalled));
    }

    [Test]
    public void ThePassOfAProjectLetRunAgain_WithNothingStartingIt_IsStalledOnceMore()
    {
        (ProjectFileReading reading, List<PieceOfWork> pieces) = WithPassUnderWay(held: null);

        Assert.That(ProjectOverview.For(reading.File!, pieces, [], [], 0).Waits.Select(each => each.Kind), Has.Member(WaitKind.ChecksStalled));
    }

    [Test]
    public void APassOfACardTheOwnerPaused_IsHeld_NotStalled() =>
        Assert.That(Held(Checked(new CheckHistory([], new PassInProgress(1)), []), "Login is paused: resume it, then Start again.")
            .ChecksStalledBecause, Is.Null);

    private const string StoppedProject = "Bug fixing is stopped: let the project run, then Start again.";

    private (ProjectFileReading Reading, List<PieceOfWork> Pieces) WithPassUnderWay(string? held)
    {
        ProjectFileReading reading = WriteBym(_folder);
        List<PieceOfWork> pieces = [.. BymPieces(_folder, live: false)];
        int index = IndexOfChecked(pieces);
        pieces[index] = Held(pieces[index] with { Checks = new CheckHistory([], new PassInProgress(1)), CheckCards = [] }, held);

        return (reading, pieces);
    }

    private static PieceOfWork Held(PieceOfWork piece, string? held) => piece with { Card = piece.Card! with { ChecksHeld = held } };

    private PieceOfWork Checked(CheckHistory checks, IReadOnlyList<PieceCard> cards)
    {
        List<PieceOfWork> pieces = [.. BymPieces(_folder, live: false)];

        return pieces[IndexOfChecked(pieces)] with { Checks = checks, CheckCards = cards };
    }

    private static int IndexOfChecked(List<PieceOfWork> pieces) =>
        pieces.FindIndex(piece => piece.Status.State == StageNodeState.Checking && piece.IsCurrentPiece && piece.Card is not null);

    private static PieceCard Card(WorkstreamRole role, SessionLifecycle lifecycle) =>
        new($"{role}-card", role == WorkstreamRole.Reviewer ? "Review: Login" : "Tests: Login", "#208DD7", lifecycle, Role: role) { ChecksFor = "builder" };
}
