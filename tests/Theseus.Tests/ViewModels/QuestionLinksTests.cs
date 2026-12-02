using Theseus.App.ViewModels;
using Theseus.Core.Domain;
using Theseus.Core.Projects;
using Theseus.Core.Questions;
using Theseus.Core.Waits;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A session's question as the owner sees it (Nigel, 2026-12-02: "W1 seems to be a hyperlink, but it just appears to flash
/// some sort of border rectangle"): its card codes lead only to cards of the asking card's project, it says who asked and in
/// which project, and its options come before answering in his own words.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class QuestionLinksTests
{
    private const string Verifier = "verifier-of-2-1";

    private const string AskedByLine = "Asked by Verifier of 2.1, in the project Worktree fixture";

    private readonly List<ViewPlace> _places = [];

    private TestProjectsFolder _folder = null!;

    private ProjectViews _views = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
        _places.Clear();
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void W1InAQuestion_DoesNotLinkToACardWhoseTitleMerelyContainsW1()
    {
        ProjectViewModel view = View("theseus", "Theseus", "Start W1 and say what its notice said?", ("guards", "Theseus 2.4 W1: the guards ship"));
        WaitItemViewModel line = Asked(view);

        Assert.That(line.Links!("W1"), Is.Null);
        Assert.That(LinkedSpans.Of(line.Question, line.Links, line.LinkTokens).Where(span => span.Follow is not null), Is.Empty);
    }

    [Test]
    public void ACodeNamingACardOfTheAskingProject_IsALinkWithItsTitle_ThatSelectsAndShowsTheCard()
    {
        ProjectViewModel view = WorktreeFixture();
        (Action Follow, string ToolTip)? target = Asked(view).Links!("W1");

        Assert.That(target?.ToolTip, Is.EqualTo("W1, in Worktree fixture"));

        target!.Value.Follow();

        Assert.That((view.Selection as PieceNodeViewModel)?.Piece.CardKey, Is.EqualTo("worktree-fixture-w1"));
        Assert.That(((PieceNodeViewModel)view.Selection!).IsShown, Is.True);
    }

    [Test]
    public void AQuestionFromProjectA_ShownWhileProjectBIsOpen_LinksNoCodeThatExistsOnlyInB()
    {
        QuestionCardCodes fromA = Asked(WorktreeFixture()).Codes!;
        ProjectViewModel b = HeadlessFixture();

        Assert.That(b.QuestionLinkTarget(fromA, "H1"), Is.Null, "H1 is a card of the open project, not of the asking card's");
        Assert.That(b.QuestionLinkTarget(fromA, "W1")?.ToolTip, Is.EqualTo("W1, in Worktree fixture"));
    }

    [Test]
    public void FollowingALinkToACardInAnotherProject_OpensThatProject_WithTheCardSelectedAndShown()
    {
        ProjectViewModel a = WorktreeFixture();
        QuestionCardCodes fromA = Asked(a).Codes!;

        HeadlessFixture().QuestionLinkTarget(fromA, "W1")!.Value.Follow();

        Assert.That(_places, Is.EqualTo(new[] { new ViewPlace("worktree-fixture", null, "card:worktree-fixture-w1") }));

        a.GoTo(_places[0].Lens, _places[0].Selection);

        Assert.That((a.Selection as PieceNodeViewModel)?.Piece.CardKey, Is.EqualTo("worktree-fixture-w1"));
        Assert.That(((PieceNodeViewModel)a.Selection!).IsShown, Is.True);
    }

    [Test]
    public void EachShownQuestion_SaysWhichCardAskedIt_AndInWhichProject()
    {
        ProjectViewModel view = WorktreeFixture();

        Assert.That(view.ShownWaits.Single(line => line.Item.CardKey == Verifier).AskedBy, Is.EqualTo(AskedByLine), "the band");
        Assert.That(view.WaitsWindow().Today.Single(line => line.Item.CardKey == Verifier).AskedBy, Is.EqualTo(AskedByLine), "Waits");
        Assert.That(Asked(view).HasAskedBy, Is.True);
    }

    [Test]
    public void AShownQuestion_OffersItsOptionsFirst_AndItsOwnWordsAnswerLast_NeverAsItsFirstButton()
    {
        WaitItemViewModel line = Asked(WorktreeFixture());

        Assert.That(line.Choices.Select(answer => answer.Label), Is.EqualTo(new[] { "Answer: Yes", "Answer: No" }));
        Assert.That(line.OwnWords?.Label, Is.EqualTo(WaitQuestions.OwnWordsLabel));
        Assert.That(line.Answers[^1].Label, Is.EqualTo(WaitQuestions.OwnWordsLabel));
        Assert.That(line.Button, Is.EqualTo("Answer: Yes"));
    }

    private static WaitItemViewModel Asked(ProjectViewModel view) => view.Waits.Single(line => line.Item.CardKey == Verifier);

    private ProjectViewModel WorktreeFixture() =>
        View("worktree-fixture", "Worktree fixture", "To find W1: start W1, note its notice. Did it say the Clones folder is not set?",
            ("worktree-fixture-w1", "W1"), ("worktree-fixture-w2", "W2"));

    private ProjectViewModel HeadlessFixture() =>
        View("headless-fixture", "Headless fixture", "Set H1 to headless?", ("headless-fixture-h1", "H1"), ("headless-fixture-t1", "T1"));

    // A project of these cards, each working a piece, and a verifier working none that asks the question.
    private ProjectViewModel View(string project, string title, string question, params (string Key, string Title)[] cards)
    {
        string rows = string.Concat(cards.Select(card => $"| {card.Key} | {card.Key} | owner/{card.Key} | a-repo |\n"));
        _folder.Write($"{project}/project.md", TestProjectsFolder.ProjectText(title,
            body: "## Phase 0: Start\n\n### Objective 0.1: Something\n- [ ] A criterion.\n\n**Pipeline:** freeform\n"
                  + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n" + rows));
        ProjectFileReading reading = Read(_folder, project);
        IReadOnlyList<PieceCard> board = [.. cards.Select(card => new PieceCard(card.Key, card.Title, "#2f80ed", SessionLifecycle.NotStarted))];
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, _ => null, board, []);
        PieceCard asker = new(Verifier, "Verifier of 2.1", "#2f80ed", SessionLifecycle.NeedsAttention)
        {
            Question = new OwnerQuestion("s", question, IsGuess: false, DateTimeOffset.UnixEpoch) { Options = ["Yes", "No"] },
        };
        ProjectOverview overview = ProjectOverview.For(reading.File!, pieces, [], [], 0, others: [asker]);

        return ProjectViewModel.Build(reading, pieces, LinksOn([], board), _views.Tabs(project), new MemorySettingsStore(),
            _views.Actions with { GoToPlace = _places.Add }, overview: overview);
    }
}
