using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects.Checks;

/// <summary>
/// Why Theseus will not start a step's review and tests is said in plain words naming the card or its project, and, where
/// the owner can lift the hold, what to do; nothing is said when nothing holds it.
/// </summary>
[TestFixture]
public class ChecksHoldTests
{
    [Test]
    public void ACardNothingHolds_HasNoReason() =>
        Assert.That(Hold(Card()).Reason, Is.Null);

    [Test]
    public void AWindowThatDoesNotRunChecks_SaysSo() =>
        Assert.That((Hold(Card()) with { RunsChecksItself = false }).Reason,
            Is.EqualTo("This window of Theseus does not start review and tests."));

    [Test]
    public void ATheseusThatCannotLaunch_SaysWhy() =>
        Assert.That((Hold(Card()) with { CannotLaunch = "Windows Terminal could not be found." }).Reason,
            Is.EqualTo("Theseus cannot start sessions: Windows Terminal could not be found."));

    [Test]
    public void ACardNotOnTheBoard_IsNamedByItsKey() =>
        Assert.That(Hold(null).Reason, Is.EqualTo("bug-fixing is not on the board."));

    [Test]
    public void AnArchivedCard_SaysRestoreIt() =>
        Assert.That(Hold(Card().Archive()).Reason, Is.EqualTo("Bug fixing is archived: restore it, then Start again."));

    [Test]
    public void ABlockedCard_SaysUnblockIt() =>
        Assert.That(Hold(Card() with { IsBlocked = true }).Reason, Is.EqualTo("Bug fixing is marked blocked: unblock it, then Start again."));

    [Test]
    public void ACardTheOwnerPaused_SaysResumeIt() =>
        Assert.That(Hold(Card().Pause()).Reason, Is.EqualTo("Bug fixing is paused: resume it, then Start again."));

    [Test]
    public void ACardAnotherPaused_NamesWhoAndWhy() =>
        Assert.That((Hold(Card().Pause("lead", "waiting on the spec")) with { PausedByTitle = "Theseus lead" }).Reason,
            Is.EqualTo("Bug fixing was paused by Theseus lead (waiting on the spec): resume it, then Start again."));

    [Test]
    public void ACardTheOwnerStopped_SaysLetItRun() =>
        Assert.That((Hold(Card()) with { StoppedByOwner = true }).Reason,
            Is.EqualTo("Bug fixing is stopped: let it run by starting it, then Start again."));

    [Test]
    public void ACardInNoProject_SaysSo() =>
        Assert.That(Hold(Card() with { Project = null }).Reason, Is.EqualTo("Bug fixing is in no project."));

    [Test]
    public void AStoppedProject_IsNamed_AndSaysLetItRun() =>
        Assert.That((Hold(Card()) with { ProjectStopped = true }).Reason,
            Is.EqualTo("Theseus is stopped: let the project run, then Start again."));

    [Test]
    public void TheOwnersHold_LeavesOutWhatIsNotHis() =>
        Assert.That((Hold(Card()) with { CannotLaunch = "Windows Terminal could not be found.", RunsChecksItself = false }).OwnerHold, Is.Null);

    [Test]
    public void TheOwnersHold_NamesAStoppedProject() =>
        Assert.That((Hold(Card()) with { ProjectStopped = true }).OwnerHold, Is.EqualTo("Theseus is stopped: let the project run, then Start again."));

    private static ChecksHold Hold(Workstream? card) =>
        new("bug-fixing") { RunsChecksItself = true, Card = card, ProjectTitle = "Theseus" };

    private static Workstream Card() =>
        new Workstream("bug-fixing", "Bug fixing", "#208DD7", false, @"C:\work", [], "Carry on.", 0, "New", false, false, false, null, [], null,
            DateTimeOffset.UnixEpoch) { Project = "theseus" };
}
