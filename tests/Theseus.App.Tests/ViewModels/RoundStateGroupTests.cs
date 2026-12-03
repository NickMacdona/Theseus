using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ClarityFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A round's pieces in Rounds and work, each under the heading of its state, as the count chips name them. "▼ 8
/// finished" was followed by built pieces not yet checked with no heading of their own, so they read as finished, and
/// pieces whose reports Nigel had confirmed sat folded under the card of their session chain.
/// </summary>
[TestFixture]
public class RoundStateGroupTests
{
    private static readonly StageNodeState[] ChipOrder =
    [
        StageNodeState.Done, StageNodeState.Busy, StageNodeState.WaitingOnYou, StageNodeState.HoldoutsNotRun,
        StageNodeState.Stuck, StageNodeState.ToDo, StageNodeState.Answered, StageNodeState.HandedOn,
        StageNodeState.RecordsElsewhere, StageNodeState.NotInProject,
    ];

    private TestProjectsFolder _folder = null!;
    private ProjectViews _views = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private ProjectViewModel Bym() => ProjectViewModel.Build(WriteBym(_folder), BymPieces(_folder),
        ProjectViewFixtures.LinksOn(BymLinks(), BymBoard()), [], _views.Settings, _views.Actions);

    private static IReadOnlyList<RoundStateGroupViewModel> Groups(RoundViewModel round) =>
        [.. round.Items.Cast<RoundStateGroupViewModel>()];

    [Test]
    public void EveryBoxOfARound_SitsUnderItsStatesHeading_InTheChipsOrder_NotUnderItsChain()
    {
        foreach (RoundViewModel round in Bym().Rounds)
        {
            IReadOnlyList<RoundStateGroupViewModel> groups = Groups(round);

            Assert.That(groups.Select(group => group.State), Is.Unique);
            Assert.That(groups.Select(group => Array.IndexOf(ChipOrder, group.State)), Is.Ordered);
            Assert.That(groups, Has.All.Matches<RoundStateGroupViewModel>(group => group.Boxes.All(box => box.State == group.State)));
            Assert.That(groups.SelectMany(group => group.Boxes), Is.EquivalentTo(round.Boxes),
                "a piece another handed work to is listed in its own state, not beneath the piece that handed it on");
        }
    }

    [Test]
    public void AHeading_IsItsChipsMarkCountAndWords_DoneFoldedAndTheRestOpen()
    {
        List<RoundStateGroupViewModel> groups = Bym().Rounds.SelectMany(Groups).ToList();
        RoundStateGroupViewModel done = groups.First(group => group.State == StageNodeState.Done);
        RoundStateGroupViewModel built = groups.First(group => group.State == StageNodeState.HoldoutsNotRun);

        Assert.That((done.Chevron, done.Text), Is.EqualTo((FoldGlyph.Folded, $"✓ {done.Boxes.Count} done")));
        Assert.That((built.Chevron, built.Text), Is.EqualTo((FoldGlyph.Open, $"◐ {built.Boxes.Count} not yet checked")));
        Assert.That(groups.Select(group => group.IsOpen), Is.EqualTo(groups.Select(group => RoundStateGroupViewModel.OpensAtFirst(group.State))));
        Assert.That(done.Titles, Is.EqualTo(string.Join(" · ", done.Boxes.Select(box => box.Title))), "folded, it names what it holds (G135)");
    }

    [Test]
    public void AHeadingsFold_IsRemembered_AndCollapseAllAndExpandAllIncludeIt()
    {
        ProjectViewModel view = Bym();
        RoundStateGroupViewModel built = view.Rounds.SelectMany(Groups).First(group => group.State == StageNodeState.HoldoutsNotRun);

        built.ToggleCommand.Execute(null);

        Assert.That(Bym().Rounds.SelectMany(Groups).First(group => group.State == StageNodeState.HoldoutsNotRun).IsOpen, Is.False);

        view.ExpandAllCommand.Execute(null);
        Assert.That(view.Rounds.SelectMany(Groups).Select(group => group.IsOpen), Has.All.True);

        view.CollapseAllCommand.Execute(null);
        Assert.That(view.Rounds.SelectMany(Groups).Select(group => group.IsOpen), Has.All.False);
    }

    [Test]
    public void SelectingABoxInAFoldedHeading_OpensIt()
    {
        ProjectViewModel view = Bym();
        RoundStateGroupViewModel done = view.Rounds.SelectMany(Groups).First(group => group.State == StageNodeState.Done);

        view.Select(done.Boxes[0]);

        Assert.That(done.IsOpen, Is.True, "Properties never shows a box that is not on screen");
    }

    [Test]
    public void NoPieceOfARound_IsHiddenBehindAHandOver_OnlyDoneWorkStartsFolded()
    {
        // git-22, 2026-11-24, on BuildYourMarket: Round 1 showed two boxes, ten folded under "Specify the GUI-parity tools"
        // and E1 lost, which Nigel read as "no other work".
        RoundViewModel round = Bym().Rounds[0];
        List<PieceNodeViewModel> shown = Groups(round).Where(group => group.IsOpen).SelectMany(group => group.Boxes).ToList();
        List<PieceNodeViewModel> folded = Groups(round).Where(group => !group.IsOpen).SelectMany(group => group.Boxes).ToList();

        Assert.That(Groups(round).SelectMany(group => group.Boxes).Select(box => box.Title), Has.Some.Contains("(E1)"));
        Assert.That(folded, Has.All.Matches<PieceNodeViewModel>(box => !RoundStateGroupViewModel.OpensAtFirst(box.State)),
            "only what asks nothing of him is folded");
        Assert.That(shown.Count + folded.Count, Is.EqualTo(round.Boxes.Count));
    }

    [Test]
    public void ARebuild_KeepsTheSelection_WithoutOpeningAHeadingByItself()
    {
        // Review of the state headings, 1: a selected piece that finished moved under the folded done heading, which the
        // rebuild opened and remembered.
        ProjectViewModel view = _views.BuildYourMarket();
        RoundStateGroupViewModel done = view.StateGroups.First(group => group.State == StageNodeState.Done);
        view.Select(done.Boxes[0]);
        done.ToggleCommand.Execute(null);

        ProjectViewModel again = _views.BuildYourMarket(previous: view);

        Assert.That(again.StateGroups.First(group => group.State == StageNodeState.Done).IsOpen, Is.False);
        Assert.That(again.Selection, Is.Not.Null);
    }

    [Test]
    public void UnderAFilter_AHeadingCountsAndNamesWhatShows_AndOpensToShowIt()
    {
        string? named = null;
        ProjectViewModel view = _views.BuildYourMarket(otherWaits: pieces =>
        {
            named = pieces.First(piece => piece.Status.State == StageNodeState.Done).Name;

            return [new WaitItem(WaitKind.ConfirmReport, "A check reported: confirm it.", [named]) { CardKey = "a-check" }];
        });
        RoundStateGroupViewModel done = view.StateGroups.First(group => group.Boxes.Any(box => box.Name == named));

        view.ToggleFilter(StageNodeState.WaitingOnYou, add: false);

        Assert.That((done.Chevron, done.Text), Is.EqualTo((FoldGlyph.Open, "✓ 1 done")));
        Assert.That(done.IsOpen, Is.True, "the match is not hidden behind its heading");
    }

    [TestCase(StageNodeState.Done, false)]
    [TestCase(StageNodeState.HandedOn, false)]
    [TestCase(StageNodeState.RecordsElsewhere, false)]
    [TestCase(StageNodeState.Answered, true)]
    [TestCase(StageNodeState.WaitingOnYou, true)]
    [TestCase(StageNodeState.Busy, true)]
    [TestCase(StageNodeState.HoldoutsNotRun, true)]
    [TestCase(StageNodeState.Stuck, true)]
    [TestCase(StageNodeState.ToDo, true)]
    [TestCase(StageNodeState.NotInProject, true)]
    public void AHeadingStartsFolded_OnlyWhenItsStateAsksNothingOfYou(StageNodeState state, bool open)
    {
        // git-22, 2026-11-24: done, handed on and kept elsewhere ask nothing of Nigel; answered waits on his ticks.
        Assert.That(RoundStateGroupViewModel.OpensAtFirst(state), Is.EqualTo(open));
    }
}
