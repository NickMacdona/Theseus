using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// Check it now takes the next step of a built piece's independent check, whatever it is, and says what it did or the one
/// reason it cannot.
/// </summary>
[TestFixture]
public class CheckNowStepTests
{
    private static CheckNowStep For(CheckNowFacts facts) => CheckNowStep.For("PR and CI status", "Theseus", facts);

    [Test]
    public void NoWriter_MakesOne()
    {
        CheckNowStep step = For(new CheckNowFacts());

        Assert.That(step.Kind, Is.EqualTo(CheckNowKind.MakeWriter));
        Assert.That(step.Sentence, Does.Contain("made and started the session that writes the independent test cases for Theseus"));
    }

    [Test]
    public void AnIdleWriter_IsStarted()
    {
        CheckNowStep step = For(new CheckNowFacts { WriterStands = true });

        Assert.That(step.Kind, Is.EqualTo(CheckNowKind.StartWriter));
        Assert.That(step.Sentence, Is.EqualTo("No test case names PR and CI status yet, so Theseus started the session that writes the "
                                              + "independent test cases for Theseus. The check starts by itself once one names it."));
    }

    [Test]
    public void AWriterTheOwnerPaused_IsAskedAbout_NeverStartedOverHim()
    {
        CheckNowStep step = For(new CheckNowFacts { WriterStands = true, WriterHeld = true });

        Assert.That(step.Kind, Is.EqualTo(CheckNowKind.AskToStartWriter));
        Assert.That(step.Sentence, Does.EndWith("is paused. Start it now?"));
    }

    [Test]
    public void AHeldWriter_IsSaidAsItIsHeld()
    {
        CheckNowStep step = For(new CheckNowFacts { WriterStands = true, WriterHeld = true, WriterHold = "was stopped by you" });

        Assert.That(step.Sentence, Does.EndWith("for Theseus was stopped by you. Start it now?"));
    }

    [Test]
    public void AStoppedProject_SaysSo_AndStartsNothing()
    {
        CheckNowStep step = For(new CheckNowFacts { ProjectStopped = true, IsNamed = true, WriterStands = true });

        Assert.That(step.Kind, Is.EqualTo(CheckNowKind.Cannot));
        Assert.That(step.Sentence, Is.EqualTo("Theseus is stopped, so Theseus starts no checks for it. Start the project with ▶ on its card first."));
    }

    [Test]
    public void ATestCaseNamingIt_StartsTheCheck()
    {
        CheckNowStep step = For(new CheckNowFacts { IsNamed = true, WriterStands = true });

        Assert.That((step.Kind, step.Sentence), Is.EqualTo((CheckNowKind.StartCheck, "Started the independent check of PR and CI status.")));
    }

    [Test]
    public void ANamedPieceThatCannotBeCheckedYet_SaysTheOneReason()
    {
        CheckNowStep step = For(new CheckNowFacts { IsNamed = true, WhyNot = "Its session is still working." });

        Assert.That((step.Kind, step.Sentence), Is.EqualTo((CheckNowKind.Cannot,
            "The independent check of PR and CI status cannot start: its session is still working.")));
    }

    [Test]
    public void AWriterAlreadyWriting_IsLeftToWrite()
    {
        CheckNowStep step = For(new CheckNowFacts { WriterStands = true, WriterRunning = true });

        Assert.That(step.Kind, Is.EqualTo(CheckNowKind.Underway));
    }

    [Test]
    public void ACheckAlreadyRunning_StartsNoSecond()
    {
        Assert.That(For(new CheckNowFacts { IsNamed = true, CheckRunning = true }).Kind, Is.EqualTo(CheckNowKind.Underway));
    }

    [Test]
    public void NoFolderToWriteIn_SaysWhy()
    {
        CheckNowStep step = For(new CheckNowFacts { WhyNoWriter = "The holdout folder C:\t is missing" });

        Assert.That(step.Kind, Is.EqualTo(CheckNowKind.Cannot));
        Assert.That(step.Sentence, Does.Contain("cannot run: the holdout folder C:\t is missing."));
    }
}
