using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ClarityFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A round's pieces in Rounds and work, phase by phase and objective by objective, top to bottom as the plan reads, each
/// under its objective's heading; no longer grouped by state.
/// </summary>
[TestFixture]
public class RoundWorkGroupTests
{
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

    [Test]
    public void EveryBoxOfARound_SitsUnderItsObjectivesHeading_InThePlansOrder()
    {
        ProjectViewModel view = Bym();
        List<string> order = [.. WriteBym(_folder).File!.Objectives.Select(objective => objective.Number)];

        foreach (RoundViewModel round in view.Rounds)
        {
            List<RoundWorkGroupViewModel> listed = [.. round.Items.Where(group => group.Objective is not null)];

            Assert.That(listed.Select(group => order.IndexOf(group.Objective!.Number)), Is.Ordered.And.Unique);
            Assert.That(listed, Has.All.Matches<RoundWorkGroupViewModel>(group =>
                group.Boxes.All(box => box.Piece.ObjectiveNumber == group.Objective!.Number)));
            Assert.That(round.Items.SelectMany(group => group.Boxes), Is.EquivalentTo(round.Boxes));
        }
    }

    [Test]
    public void TheFirstHeadingOfEachPhase_CarriesThePhasesTitle_AndNoHeadingNamesAState()
    {
        foreach (RoundViewModel round in Bym().Rounds)
        {
            List<RoundWorkGroupViewModel> listed = [.. round.Items.Where(group => group.Objective is not null)];

            Assert.That(listed.Where(group => group.StartsPhase).Select(group => group.PhaseTitle), Is.Unique);
            Assert.That(listed[0].StartsPhase, Is.True);
            Assert.That(listed.Select(group => group.Text), Has.All.Not.Contains("✓"), "named by its objective, not by a state");
        }
    }

    [Test]
    public void AHeadingsFold_IsRemembered_AndExpandAllIncludesIt()
    {
        ProjectViewModel view = Bym();
        RoundWorkGroupViewModel group = view.WorkGroups.First(each => each.IsOpen);
        string name = group.FoldName;

        group.ToggleCommand.Execute(null);

        Assert.That(Bym().WorkGroups.First(each => each.FoldName == name).IsOpen, Is.False);

        view.ExpandAllCommand.Execute(null);
        Assert.That(view.WorkGroups.Select(each => each.IsOpen), Has.All.True);
    }

    [Test]
    public void SelectingABoxInAFoldedHeading_OpensIt()
    {
        ProjectViewModel view = Bym();
        RoundWorkGroupViewModel group = view.WorkGroups.First();
        group.ToggleCommand.Execute(null);

        view.Select(group.Boxes[0]);

        Assert.That(group.IsOpen, Is.True, "Properties never shows a box that is not on screen");
    }

    [Test]
    public void UnderAFilter_AHeadingOpensToShowWhatMatches()
    {
        string? named = null;
        ProjectViewModel view = _views.BuildYourMarket(otherWaits: pieces =>
        {
            named = pieces.First(piece => piece.Status.State == StageNodeState.Done).Name;

            return [new WaitItem(WaitKind.ConfirmReport, "A check reported: confirm it.", [named]) { CardKey = "a-check" }];
        });
        RoundWorkGroupViewModel group = view.WorkGroups.First(each => each.Boxes.Any(box => box.Name == named));
        group.ToggleCommand.Execute(null);

        view.ToggleFilter(StageNodeState.WaitingOnYou, add: false);

        Assert.That(group.IsOpen, Is.True, "the match is not hidden behind its heading");
    }

    [Test]
    public void AnObjectiveMarkedDone_StartsFolded_TheRestOpen()
    {
        ProjectFile file = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 1: S (Under way)\n\n"
            + "### Objective 1.1: Built (Done)\n- [x] One.\n\n**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n\n"
            + "### Objective 1.2: Building (Under way)\n- [ ] One.\n\n**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;
        RoundWorkGroupViewModel done = new(1, file.Objectives[0], "Phase 1: S", true, [], true, _ => { });
        RoundWorkGroupViewModel building = new(1, file.Objectives[1], "Phase 1: S", false, [], true, _ => { });

        Assert.That((done.StartsOpen, building.StartsOpen), Is.EqualTo((false, true)));
        Assert.That(building.Text, Is.EqualTo("1.2 Building · Under way"));
    }
}
