using Theseus.Core.Domain;
using Theseus.Core.Projects;
using Theseus.Core.Running;
using static Theseus.Tests.Running.RunRecords;

namespace Theseus.Tests.Projects;

/// <summary>
/// A scenario writer that wrote nothing for built work is started once more in a fresh session, then Theseus asks one plain
/// question, counted from the writer's own runs, so a restart neither forgets nor repeats them (Nigel, 2026-11-28: "how do
/// we make it happen automatically?").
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
        var fruitless = WriterRetry.Fruitless([WriterRun()], "writer", Unnamed);

        Assert.That((fruitless, WriterRetry.MayStart(fruitless)), Is.EqualTo((1, true)));
    }

    [Test]
    public void TwoRunsForTheSameWork_StopTheStarts()
    {
        var fruitless = WriterRetry.Fruitless([WriterRun(), WriterRun()], "writer", Unnamed);

        Assert.That((fruitless, WriterRetry.MayStart(fruitless)), Is.EqualTo((2, false)));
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

        Assert.That(WriterRetry.Fruitless(runs, "WRITER", Unnamed), Is.EqualTo(1),
            "a run started by hand for nothing, a handoff run, or one for other work does not count against this work");
    }

    [Test]
    public void NewlyBuiltWork_GetsFreshTries()
    {
        Assert.That(WriterRetry.Fruitless([WriterRun(), WriterRun()], "writer", ["finished-sessions-end"]), Is.Zero);
    }

    [Test]
    public void TheQuestion_IsOnePlainLine_WithRunItAgain()
    {
        var writer = new Workstream("writer", "Write holdout scenarios for Theseus", "#208DD7", false, @"C:\t", [], "Write them.", 0,
            "New", false, false, false, "session-1", [], null, DateTimeOffset.UnixEpoch) { Role = WorkstreamRole.ScenarioWriter };
        PieceOfWork[] pieces = [new("pr-ci-status", "card-a", "PR and CI status", null, null, null, null, false, []) { Title = "PR and CI status" }];

        var question = WriterRetry.Question("Theseus", writer, pieces, 2);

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
