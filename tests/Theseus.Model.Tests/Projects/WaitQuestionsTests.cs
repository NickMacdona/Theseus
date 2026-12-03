using Theseus.Model.Projects;
using Theseus.Model.Waits;

namespace Theseus.Tests.Projects;

/// <summary>
/// Every kind of wait is a question with at least one answer, and no Theseus word stands alone on it (1.6b, spec accepted
/// 2026-11-28; Nigel 2026-11-27: "it's not clear what a breaker is in this context").
/// </summary>
[TestFixture]
public class WaitQuestionsTests
{
    // One wait of every kind, worded as Theseus raises it, with the internal words the raisers use today.
    private static IEnumerable<WaitItem> EveryKind()
    {
        DateTimeOffset since = new DateTimeOffset(2026, 11, 27, 8, 14, 0, TimeSpan.Zero);

        foreach (WaitKind kind in Enum.GetValues<WaitKind>().Where(kind => kind != WaitKind.Delivering))
        {
            yield return new WaitItem(kind, "Its holdout scenarios are not written, so the verifier cannot run; its breaker tripped.", ["piece"])
            {
                CardKey = "card",
                Subject = "Pull request and CI status on cards",
                Who = kind == WaitKind.Outside ? "the gateway team" : null,
                Ask = "an answer",
                Question = kind is WaitKind.Answer or WaitKind.Decide or WaitKind.Outside ? "Which route should the check take?" : null,
                Options = kind switch
                {
                    WaitKind.Answer or WaitKind.Decide => ["A scratch harness in %TEMP%", "I sign in"],
                    WaitKind.KeepInOneProject => ["alpha", "beta"],
                    _ => [],
                },
                Holds = "objective 1.7, The independent check actually runs",
                NextPhase = 2,
                Since = since,
                AndStart = true,
            };
        }
    }

    [TestCaseSource(nameof(EveryKind))]
    public void EveryKind_IsAQuestion_WithAtLeastOneAnswer_EachSayingWhatHappensNext(WaitItem item)
    {
        WaitQuestion question = WaitQuestions.For(item)!;

        Assert.That(question.Question, Does.EndWith("?"), item.Kind.ToString());
        Assert.That(question.Answers, Is.Not.Empty);
        Assert.That(question.Answers, Has.All.Matches<WaitAnswer>(answer => answer.Label.Length > 0 && answer.Then.EndsWith('.')));
    }

    [TestCaseSource(nameof(EveryKind))]
    public void NoWait_UsesATheseusWord_WithoutItsPlainMeaning(WaitItem item)
    {
        WaitQuestion question = WaitQuestions.For(item)!;

        Assert.That(PlainWords.Unexplained(question.Question), Is.Empty, item.Kind.ToString());
        Assert.That(PlainWords.Unexplained(question.Why), Is.Empty, item.Kind.ToString());
        Assert.That(question.Answers.Select(answer => answer.Label), Has.None.Matches<string>(PlainWords.UsesAny),
            "a button says its outcome in plain words");
        Assert.That(question.Answers.Select(answer => answer.Then), Has.All.Matches<string>(then => PlainWords.Unexplained(then).Count == 0));
    }

    [Test]
    public void NoButton_IsAGenericVerb()
    {
        List<string> labels = EveryKind().SelectMany(item => WaitQuestions.For(item)!.Answers).Select(answer => answer.Label).ToList();

        Assert.That(labels, Has.None.EqualTo("Respond…").And.None.EqualTo("Mark done").And.None.EqualTo("Focus").And.None.EqualTo("OK")
            .And.None.EqualTo("Independent check…").And.None.EqualTo("Options…"));
    }

    [Test]
    public void AnAnswerOnItsWay_IsNotAWait()
    {
        Assert.That(WaitQuestions.For(new WaitItem(WaitKind.Delivering, "Auth asks which cache", [])), Is.Null);
    }

    [Test]
    public void APause_IsSaidPlainly_AndOffersToRunAgainOrStayPaused()
    {
        WaitQuestion question = WaitQuestions.For(EveryKind().Single(item => item.Kind == WaitKind.ResetBreaker))!;

        Assert.That(question.Question, Does.Contain("was paused after several runs in a row with no progress, to save time and money"));
        Assert.That(question.Answers.Select(answer => answer.Label), Is.EqualTo(new[] { "Let it run again", "Leave it paused" }));
        Assert.That(question.Why, Does.Contain("Since 27 Nov"));
    }

    [Test]
    public void ASessionsQuestion_OffersEachOption_AsAnAnswer_ThenOwnWords()
    {
        WaitQuestion question = WaitQuestions.For(EveryKind().Single(item => item.Kind == WaitKind.Answer))!;

        Assert.That(question.Answers.Select(answer => answer.Label),
            Is.EqualTo(new[] { "Answer: A scratch harness in %TEMP%", "Answer: I sign in", WaitQuestions.OwnWordsLabel }));
        Assert.That(question.Answers[0], Has.Property(nameof(WaitAnswer.Value)).EqualTo("A scratch harness in %TEMP%"));
    }

    [Test]
    public void APromptInATerminal_OffersTheTerminal()
    {
        WaitQuestion question = WaitQuestions.For(new WaitItem(WaitKind.Answer, "Waits at a prompt", []) { InTerminal = true, Subject = "Auth" })!;

        Assert.That((question.Question, question.Answers.Single().Action),
            Is.EqualTo(("Auth is waiting for you in its terminal. Go there?", WaitAnswerAction.GoToTerminal)));
    }

    [Test]
    public void AnOlderAskWithNoOptions_IsAnsweredInOwnWords_OrPutOff()
    {
        WaitQuestion question = WaitQuestions.For(new WaitItem(WaitKind.Decide, "A night to run it (objective 2.4).", [])
        {
            Ask = "A night to run it",
            Question = "A night to run it",
            NextPhase = 3,
        })!;

        Assert.That(question.Answers.Select(answer => answer.Action), Is.EqualTo(new[] { WaitAnswerAction.OwnWords, WaitAnswerAction.NotNow }));
        Assert.That(question.Answers[1].Label, Is.EqualTo("Not now: ask me when phase 3 starts"));
    }

    [Test]
    public void AnAskAlreadyHeldForLater_IsNotOfferedNotNowAgain_AndSaysWhenItIsAsked()
    {
        WaitQuestion question = WaitQuestions.For(new WaitItem(WaitKind.Decide, "x", []) { Question = "When should it start?", Options = ["Now"], LaterPhase = 5, NextPhase = 2 })!;

        Assert.That(question.Answers.Select(answer => answer.Action), Has.No.Member(WaitAnswerAction.NotNow));
        Assert.That(question.Why, Does.Contain("Asked for when phase 5 starts."));
    }

    [Test]
    public void AStoppedProject_AndAPausedWriter_EachHaveTheirOwnAnswer()
    {
        WaitQuestion Of(CheckBlock block) => WaitQuestions.For(new WaitItem(WaitKind.CheckCannotRun, "x", []) { CheckBlock = block, Subject = "Auth" })!;

        Assert.That(Of(CheckBlock.ProjectStopped).Answers.Single().Action, Is.EqualTo(WaitAnswerAction.StartProject));
        Assert.That(Of(CheckBlock.WriterPaused).Answers.Single().Action, Is.EqualTo(WaitAnswerAction.LetItRun));
        Assert.That(Of(CheckBlock.None).Answers.Single().Action, Is.EqualTo(WaitAnswerAction.WayOn));
    }

    [Test]
    public void AWriterYouPaused_OffersLeaveItPaused_OnceItsPauseHasATime()
    {
        WaitQuestion question = WaitQuestions.For(new WaitItem(WaitKind.CheckCannotRun, "x", [])
        {
            CheckBlock = CheckBlock.WriterPaused,
            Subject = "Auth",
            CardKey = "writer",
            Since = DateTimeOffset.UnixEpoch,
        })!;

        Assert.That(question.Answers.Select(answer => answer.Action), Is.EqualTo(new[] { WaitAnswerAction.LetItRun, WaitAnswerAction.LeavePaused }));
    }

    [Test]
    public void Explain_PutsTheMeaningAfterTheFirstUse_AndLeavesAnExplainedTextAlone()
    {
        string explained = PlainWords.Explain("Its breaker tripped; the breaker stays.");

        Assert.That(explained, Is.EqualTo("Its breaker (paused after several runs in a row with no progress, to save time and money) tripped; the breaker stays."));
        Assert.That(PlainWords.Explain(explained), Is.EqualTo(explained));
        Assert.That(PlainWords.Unexplained("A gateway to the specification"), Is.Empty, "only whole words, not parts of others");
    }

    [Test]
    public void ATerminalWait_SaysWhatHoldsIt_NotTheBoardsStatusLine()
    {
        WaitItem item = new WaitItem(WaitKind.Answer, "Auth needs your permission to use Bash; answer it in its tab.", ["piece"])
        {
            CardKey = "card",
            Subject = "Auth",
            InTerminal = true,
            Prompt = "It needs your permission to use Bash.",
        };

        WaitQuestion question = WaitQuestions.For(item)!;

        Assert.That(question.Why, Is.EqualTo("It needs your permission to use Bash. It does nothing until you answer there."));
    }

    [Test]
    public void ATerminalWait_WithNoPromptKnown_SaysOnlyThatItWaits()
    {
        WaitItem item = new WaitItem(WaitKind.Answer, "Auth: You; it does nothing until you answer.", ["piece"]) { Subject = "Auth", InTerminal = true };

        Assert.That(WaitQuestions.For(item)!.Why, Is.EqualTo("It does nothing until you answer there."));
    }

    [Test]
    public void AReportWait_SaysWhatWaitsOnIt_NotHowToConfirmItOnTheBoard()
    {
        WaitItem item = new WaitItem(WaitKind.ConfirmReport, "Auth reported back: read it and confirm it on the board, which lets its objective's criteria be ticked.", ["piece"])
        {
            CardKey = "card",
            Subject = "Auth",
        };

        string why = WaitQuestions.For(item)!.Why;

        Assert.That(why, Is.EqualTo("Nothing it reports is ticked off until you accept or reject it."));
        Assert.That(why, Does.Not.Contain("on the board"));
    }
}
