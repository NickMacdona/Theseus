using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A question on the Waiting for you tab is answered there, with the answers the project view gives the same question,
/// and Open card shows the card on the board rather than its properties, which hold no question.
/// </summary>
[TestFixture]
public class WaitingQuestionActionsTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private readonly List<string> _done = [];
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _done.Clear();
        _folder = TestProjectsFolder.Create();
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private WaitingQuestionActions Actions() => new((key, given) => _done.Add($"answer {key} {given ?? "in own words"}"),
        key => _done.Add($"terminal {key}"), key => _done.Add($"not a question {key}"), key => _done.Add($"board {key}"));

    private static OwnerQuestion Asked(bool guess = false) =>
        new("session-v", "Which store holds the tokens?", guess, Nine) { Options = ["Blob", "Table"] };

    [Test]
    public void AQuestionRow_OffersTheAnswersTheProjectViewGivesTheSameQuestion()
    {
        OwnerQuestion question = Asked();
        string asking = BuildYourMarketCards.Single(entry => entry.Piece == "bym-mcp-identity").Card;
        IReadOnlyList<PieceCard> cards =
        [
            .. BuildYourMarketBoard().Select(card => card.Key == asking
                ? card with { Lifecycle = SessionLifecycle.NeedsAttention, Question = question }
                : card),
        ];
        ProjectViewModel view = new ProjectViews(_folder).BuildYourMarket(cards: cards);
        WaitItemViewModel line = view.Waits.Single(wait => wait.Item.Kind == WaitKind.Answer && wait.Item.CardKey == asking);

        WaitingQuestionRow row = Actions().Row(asking, asking, question, prompt: null);

        Assert.Multiple(() =>
        {
            Assert.That(row.Answers.Select(answer => answer.Label), Is.EqualTo(line.Answers.Select(answer => answer.Label)));
            Assert.That(row.Choices.Select(answer => answer.Label), Is.EqualTo(new[] { "Answer: Blob", "Answer: Table" }));
            Assert.That(row.OwnWordsLabel, Is.EqualTo("Answer in my own words…"));
        });
    }

    [Test]
    public void EachAnswer_AnswersTheCard_WithItsOptionOrInHisOwnWords()
    {
        WaitingQuestionRow row = Actions().Row("w7", "W7", Asked(), prompt: null);

        foreach (WaitAnswerViewModel answer in row.Answers)
        {
            answer.Command.Execute(null);
        }

        Assert.That(_done, Is.EqualTo(new[] { "answer w7 Blob", "answer w7 Table", "answer w7 in own words" }));
    }

    [Test]
    public void ACardStoppedAtAPrompt_OffersOnlyItsTerminal()
    {
        WaitingQuestionRow row = Actions().Row("w7", "W7", Asked(), new PermissionPrompt("session-v", "Claude needs your permission to use Bash", Nine));

        row.Answers.Single().Command.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(row.Answers.Select(answer => answer.Label), Is.EqualTo(new[] { "Go to its terminal" }));
            Assert.That(row.Text, Is.EqualTo("Needs your permission to use Bash"));
            Assert.That(_done, Is.EqualTo(new[] { "terminal w7" }));
        });
    }

    [Test]
    public void AGuess_SaysItIsOne_AndCanBeClearedAsNotAQuestion()
    {
        WaitingQuestionRow guess = Actions().Row("w7", "W7", Asked(guess: true), prompt: null);
        WaitingQuestionRow asked = Actions().Row("w7", "W7", Asked(), prompt: null);

        guess.NotAQuestion!.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(guess.Text, Is.EqualTo("Probably asking you something: Which store holds the tokens?"));
            Assert.That(guess.IsGuess, Is.True);
            Assert.That(asked.NotAQuestion, Is.Null, "a question asked outright is not cleared as a guess");
            Assert.That(_done, Is.EqualTo(new[] { "not a question w7" }));
        });
    }

    [Test]
    public void OpenCard_ShowsTheCardOnTheBoard()
    {
        Actions().Row("w7", "W7", Asked(), prompt: null).Show!.Execute(null);

        Assert.That(_done, Is.EqualTo(new[] { "board w7" }));
    }

    [Test]
    public void ARefreshThatChangesNoQuestion_KeepsTheRows()
    {
        WaitingForYouViewModel waiting = new();
        waiting.SetQuestions([Actions().Row("w7", "W7", Asked(), prompt: null)]);
        WaitingQuestionRow shown = waiting.Questions.Single();

        waiting.SetQuestions([Actions().Row("w7", "W7", Asked(), prompt: null)]);

        Assert.That(waiting.Questions.Single(), Is.SameAs(shown), "rebuilding the row would take the focus from its buttons");
    }
}
