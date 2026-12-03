using Theseus.Model.Breakers;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// When what keeps a project's built pieces from their independent check is the project or its scenario writer, not the
/// build, Waits for you says so in plain words with what clears it (Nigel, 2026-11-25: "1 busy ... and 9 not yet checked
/// ... how to I make the checks run"). Both projects' writers had tripped their breakers, and each build only said no
/// scenario named it.
/// </summary>
[TestFixture]
public class CheckHoldTests
{
    private static readonly IReadOnlyList<PieceOfWork> Waiting =
    [
        Piece("lead-search", "Lead search"),
        Piece("lead-notes", "Lead notes"),
    ];

    private static PieceOfWork Piece(string name, string title) =>
        new(name, "card-" + name, title, null, null, null, null, false, []) { Title = title };

    private static Workstream Writer(BreakerTrip? breaker = null) =>
        new("writer", "Write holdout scenarios for LeadPro", "#208DD7", false, @"C:\holdouts", [], "Write them.", 0, "New", false, false,
            false, "session-1", [], null, DateTimeOffset.UnixEpoch)
        {
            Role = WorkstreamRole.ScenarioWriter,
            Breaker = breaker,
            IsPaused = breaker is not null,
        };

    private static readonly BreakerTrip NoProgress = new(BreakerKind.NoProgress,
        "Breaker tripped: 3 runs in a row with no new commit, record, tick or report.", DateTimeOffset.UnixEpoch);

    private static WaitItem? For(bool projectStopped = false, Workstream? writer = null, bool writerHeld = false,
        Func<PieceOfWork, bool>? isNamed = null) =>
        CheckHold.For("LeadPro", projectStopped, Waiting, isNamed ?? (_ => false), writer, writerHeld);

    [Test]
    public void AWriterStoppedByItsBreaker_IsNamed_WithWhy_AndResetBreakerOnItsCard()
    {
        WaitItem wait = For(writer: Writer(NoProgress), writerHeld: true)!;

        Assert.Multiple(() =>
        {
            Assert.That(wait.Kind, Is.EqualTo(WaitKind.ResetBreaker));
            Assert.That(wait.CardKey, Is.EqualTo("writer"));
            Assert.That(wait.Pieces, Is.EqualTo(new[] { "lead-search", "lead-notes" }));
            Assert.That(wait.Text, Does.StartWith("Until it runs, 2 builds (Lead search, Lead notes) cannot be checked:"));
            Assert.That(wait.Text, Does.Contain("no independent test case covers them yet"));
            Assert.That(wait.Subject, Is.EqualTo("The session that writes the independent test cases (Write holdout scenarios for LeadPro)"));
            Assert.That(wait.Text, Does.Contain("3 runs in a row with no new commit, record, tick or report"));
            Assert.That(wait.AndStart, Is.True, "Theseus made it, so letting it run again starts it");
        });
    }

    [Test]
    public void AWriterTheOwnerPaused_IsNamed_WithStartItFromItsCard()
    {
        WaitItem wait = For(writer: Writer(), writerHeld: true)!;

        Assert.That((wait.Kind, wait.CheckBlock, wait.CardKey), Is.EqualTo((WaitKind.CheckCannotRun, Theseus.Model.Waits.CheckBlock.WriterPaused, "writer")));
        Assert.That(wait.Text, Does.Contain("Write holdout scenarios for LeadPro writes them"));
    }

    [Test]
    public void AWriterTheOwnerPaused_SaysSinceWhen_SoLeavingItPausedHoldsForThatPause()
    {
        DateTimeOffset at = new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

        Assert.That(For(writer: Writer() with { IsPaused = true, PausedUtc = at }, writerHeld: true)!.Since, Is.EqualTo(at));
        Assert.That(For(writer: Writer() with { IsPaused = true, PausedBy = "lead", PausedUtc = at }, writerHeld: true)!.Since, Is.Null,
            "a session's pause is that session's to lift");
    }

    [Test]
    public void AStoppedProject_SaysTheseusStartsNoChecks_UntilItIsStarted_ForNamedBuildsToo()
    {
        WaitItem wait = For(projectStopped: true, writer: Writer(NoProgress), writerHeld: true, isNamed: _ => true)!;

        Assert.Multiple(() =>
        {
            Assert.That(wait.Kind, Is.EqualTo(WaitKind.CheckCannotRun));
            Assert.That(wait.Pieces, Has.Count.EqualTo(2));
            Assert.That(wait.Text, Does.Contain("LeadPro is stopped, so Theseus starts no independent checks"));
            Assert.That(wait.CheckBlock, Is.EqualTo(Theseus.Model.Waits.CheckBlock.ProjectStopped), "answered by Start the project");
        });
    }

    [Test]
    public void OnlyTheBuildsNoScenarioNames_WaitForTheWriter()
    {
        WaitItem wait = For(writer: Writer(NoProgress), writerHeld: true, isNamed: piece => piece.Name == "lead-search")!;

        Assert.That(wait.Pieces, Is.EqualTo(new[] { "lead-notes" }));
        Assert.That(wait.Text, Does.StartWith("Until it runs, Lead notes cannot be checked:"));
        Assert.That(wait.Text, Does.Contain("no independent test case covers it yet"));
    }

    [Test]
    public void AWriterThatIsFree_OrNoWriter_OrNothingWaiting_IsNotThisLine()
    {
        Assert.That(For(writer: Writer()), Is.Null, "a free writer is started by Theseus; the build's own reason covers the rest");
        Assert.That(For(), Is.Null);
        Assert.That(CheckHold.For("LeadPro", projectStopped: true, [], _ => false, null, false), Is.Null);
        Assert.That(For(writer: Writer(NoProgress), writerHeld: true, isNamed: _ => true), Is.Null, "every build is named");
    }
}
