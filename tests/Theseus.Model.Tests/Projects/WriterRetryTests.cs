using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Running;
using static Theseus.Tests.Running.RunRecords;

namespace Theseus.Tests.Projects;

/// <summary>
/// A scenario writer that wrote nothing for built work is started once more in a fresh session, then Theseus asks one plain
/// question, counted for each piece from the writer's own runs, so a restart neither forgets nor repeats them (Nigel,
/// 2026-11-28: "how do we make it happen automatically?").
/// </summary>
[TestFixture]
public class WriterRetryTests
{
    private static readonly IReadOnlyList<string> Unnamed = ["pr-ci-status"];

    private static RunRecord WriterRun(string writer = "writer", IReadOnlyList<string>? forWork = null, bool handoff = false) =>
        Run(writer, progress: false, handoff: handoff) with { ForWork = forWork ?? ["pr-ci-status"] };

    [Test]
    public void AWriterNotYetRunForTheWork_MayBeStarted()
    {
        Assert.That(WriterRetry.MayStart(WriterRetry.Fruitless([], "writer", Unnamed)), Is.True);
    }

    [Test]
    public void ANoProgressRun_IsRetriedOnce()
    {
        IReadOnlyDictionary<string, int> tries = WriterRetry.Fruitless([WriterRun()], "writer", Unnamed);

        Assert.That((tries["pr-ci-status"], WriterRetry.MayStart(tries)), Is.EqualTo((1, true)));
    }

    [Test]
    public void TwoRunsForTheSameWork_StopTheStarts()
    {
        IReadOnlyDictionary<string, int> tries = WriterRetry.Fruitless([WriterRun(), WriterRun()], "writer", Unnamed);

        Assert.That((WriterRetry.MayStart(tries), WriterRetry.Spent(tries)), Is.EqualTo((false, new[] { "pr-ci-status" })));
    }

    [Test]
    public void TheCount_IsKeyedOnTheWritersRunsForThatWork_NotOnOtherCardsOrOtherWork()
    {
        RunRecord[] runs =
        [
            WriterRun("another-writer"),
            WriterRun(forWork: ["card-branches"]),
            WriterRun(forWork: []),
            WriterRun(handoff: true),
            WriterRun(forWork: ["PR-CI-STATUS", "card-branches"]),
        ];

        Assert.That(WriterRetry.Fruitless(runs, "WRITER", Unnamed)["pr-ci-status"], Is.EqualTo(1),
            "a run started by hand for nothing, a handoff run, or one for other work does not count against this work");
    }

    [Test]
    public void WorkBuiltSince_HasTriesOfItsOwn_SoOnePieceThatDefeatsTheWriterHoldsUpNoOther()
    {
        IReadOnlyDictionary<string, int> tries = WriterRetry.Fruitless([WriterRun(), WriterRun()], "writer", ["pr-ci-status", "finished-sessions-end"]);

        Assert.That((WriterRetry.MayStart(tries), WriterRetry.Spent(tries)), Is.EqualTo((true, new[] { "pr-ci-status" })),
            "review, 2026-11-29: one total across both would have stopped the writer for work never tried");
    }

    [Test]
    public void TheKey_ChangesWithEveryRunCounted()
    {
        string once = WriterRetry.Key(WriterRetry.Fruitless([WriterRun()], "writer", Unnamed));
        string twice = WriterRetry.Key(WriterRetry.Fruitless([WriterRun(), WriterRun()], "writer", Unnamed));

        Assert.That(once, Is.Not.EqualTo(twice), "so the next try needs no restart of Theseus");
    }

    [Test]
    public void TheQuestion_IsOnePlainLine_WithRunItAgain()
    {
        Workstream writer = new Workstream("writer", "Write holdout scenarios for Theseus", "#208DD7", false, @"C:\t", [], "Write them.", 0,
            "New", false, false, false, "session-1", [], null, DateTimeOffset.UnixEpoch) { Role = WorkstreamRole.ScenarioWriter };
        PieceOfWork[] pieces = [new("pr-ci-status", "card-a", "PR and CI status", null, null, null, null, false, []) { Title = "PR and CI status" }];

        WaitItem question = WriterRetry.Question("Theseus", writer, pieces, 2);

        Assert.Multiple(() =>
        {
            Assert.That(question.Text, Is.EqualTo(
                "The session that writes the independent test cases for Theseus ran twice and wrote nothing for PR and CI status. Run it again, or look at it?"));
            Assert.That((question.Kind, question.Button, question.CardKey), Is.EqualTo((WaitKind.WriterWroteNothing, "Run it again", "writer")));
            Assert.That(question.Pieces, Is.EqualTo(new[] { "pr-ci-status" }));
            Assert.That(question.Text, Does.Not.Contain("holdout").And.Not.Contain("verifier").And.Not.Contain("breaker"));
        });
    }
}
