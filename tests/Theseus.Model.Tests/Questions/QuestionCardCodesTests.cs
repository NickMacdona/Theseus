using Theseus.Model.Questions;

namespace Theseus.Tests.Questions;

/// <summary>
/// Which card a code in a session's question names (Nigel, 2026-12-02: "there are references to W1, T1, H1-H4 etc. I dont
/// know what these are"): only a card of the asking card's project whose whole title is the code.
/// </summary>
[TestFixture]
public class QuestionCardCodesTests
{
    private static readonly QuestionAsker Verifier = new("verifier", "Verifier of 2.1", "worktree-fixture", "Worktree fixture");

    [Test]
    public void ACode_NamesTheCardWhoseWholeTitleItIs()
    {
        QuestionCardCodes codes = new(Verifier, [new NamedCard("worktree-fixture-w1", "W1"), new NamedCard("worktree-fixture-w2", "W2")]);

        Assert.That(codes.Named("W1"), Is.EqualTo(new NamedCard("worktree-fixture-w1", "W1")));
        Assert.That(codes.Named("W3"), Is.Null, "no such card in the asking card's project");
    }

    [Test]
    public void ACode_NeverNamesACardWhoseTitleOnlyContainsIt()
    {
        QuestionCardCodes codes = new(Verifier, [new NamedCard("guards", "Theseus 2.4 W1: the guards ship with Theseus")]);

        Assert.That(codes.Named("W1"), Is.Null);
    }

    [Test]
    public void TheCodesFoundInAQuestion_AreEachLetterAndNumber()
    {
        QuestionCardCodes codes = new(Verifier, []);

        Assert.That(codes.Tokens.Matches("Set H1–H4 and Q1–Q4 (leave T1 unset), then start T1 or W12.").Select(match => match.Value),
            Is.EqualTo(new[] { "H1", "H4", "Q1", "Q4", "T1", "T1", "W12" }));
    }

    [Test]
    public void TheAsker_IsSaidByItsCardsTitleAndItsProjectsTitle()
    {
        Assert.That(Verifier.Line, Is.EqualTo("Asked by Verifier of 2.1, in the project Worktree fixture"));
    }

    [Test]
    public void AQuestionRecordedWithoutItsCard_SaysOnlyItsProject()
    {
        Assert.That(new QuestionAsker(null, null, "worktree-fixture", "Worktree fixture").Line, Is.EqualTo("Asked in the project Worktree fixture"));
    }
}
