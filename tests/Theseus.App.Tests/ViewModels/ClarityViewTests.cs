using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ClarityFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// 1.1f's view on its two fixtures: rounds as the top level with the change banner, title bars, gate diamonds, and the
/// folded box's one action (A2, A3, C10 to C14, D21, H38). A round's state headings are RoundStateGroupTests'.
/// </summary>
[TestFixture]
public class ClarityViewTests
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

    private ProjectViewModel Bym()
    {
        ProjectFileReading reading = WriteBym(_folder);
        IReadOnlyList<PieceOfWork> pieces = BymPieces(_folder);

        return ProjectViewModel.Build(reading, pieces, ProjectViewFixtures.LinksOn(BymLinks(), BymBoard()), [], _views.Settings, _views.Actions);
    }

    private ProjectViewModel Theseus(IReadOnlyList<Link>? links = null)
    {
        ProjectFileReading reading = WriteTheseus(_folder);
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, slug => reading.Artefacts[slug].SpecHash is { } hash
            ? new SpecAcceptance(ClarityFixtures.Theseus, slug, hash, DateTimeOffset.UnixEpoch)
            : null, TheseusBoard(), links ?? []);

        return ProjectViewModel.Build(reading, pieces, ProjectViewFixtures.LinksOn(links ?? [], TheseusBoard()), [], _views.Settings,
            _views.Actions);
    }

    private static PieceNodeViewModel Box(ProjectViewModel view, string name) => view.AllNodes.Single(node => node.Name == name);

    [Test]
    public void BuildYourMarket_ListsItsTwoRounds_Round1Folded_AndRound2Open()
    {
        ProjectViewModel view = Bym();

        Assert.That(view.Rounds.Select(round => (round.Title, round.Dates, round.IsOpen)), Is.EqualTo(new[]
        {
            ("Round 1: Specify, then build release 2a", "18 Nov – 21 Nov", false),
            ("Round 2: GUI parity", "21 Nov – now", true),
        }));
    }

    [Test]
    public void TheChangeBanner_SitsBeforeTheLaterRound_SayingWhenWhoAndWhy_AndNamingItsObjectives()
    {
        IReadOnlyList<RoundViewModel> rounds = Bym().Rounds;

        Assert.That(rounds[0].HasBanner, Is.False);
        Assert.That(rounds[1].Banner, Is.EqualTo(
            "⟲ The requirements changed, 21 Nov 2026, by Nigel. The tool catalogue was built from support tickets, not from what the GUI offers"));
        Assert.That(rounds[1].BannerObjectives, Is.EqualTo("Objectives added or reopened: 1.7, 1.8, 1.9, 1.10."));
    }

    [Test]
    public void ARound_SetsOutToMeetItsObjectives_EachWithItsCriteriaTicked()
    {
        IReadOnlyList<RoundObjectiveViewModel> chips = Bym().Rounds[1].Objectives;

        Assert.That(chips.Select(chip => chip.Text), Is.EqualTo(new[]
        {
            "1.7 GUI parity, table-backed reads", "1.8 GUI parity, search-backed reads",
            "1.9 Search, table and blob read access (option A, D12)", "1.10 Specify the GUI-parity tools",
        }));
        Assert.That(chips[3].CriteriaText, Is.EqualTo("1 of 2 criteria met"));
        Assert.That(chips[3].FilledWidth, Is.EqualTo(30));
    }

    [Test]
    public void EachRound_HoldsItsOwnPieces()
    {
        IReadOnlyList<RoundViewModel> rounds = Bym().Rounds;

        Assert.That(rounds[0].Boxes.Select(box => box.Title), Does.Contain("Specify the BuildYourMarket MCP server"));
        Assert.That(rounds[1].Boxes.Select(box => box.Name), Is.SupersetOf(new[]
        {
            "bym-mcp-gui-table-reads", "bym-mcp-gui-search-reads", "bym-mcp-search-blob-access",
        }));
        Assert.That(rounds[0].Boxes.Intersect(rounds[1].Boxes), Is.Empty);
    }

    [Test]
    public void AFileWithNoRounds_ShowsRound1Open()
    {
        RoundViewModel round = Theseus().Rounds.Single();

        Assert.That((round.Title, round.IsOpen, round.HasBanner), Is.EqualTo(("Round 1", true, false)));
    }

    [Test]
    public void ARoundsFold_IsRemembered_AndCollapseAllLeavesRoundsAlone()
    {
        ProjectViewModel view = Bym();
        view.Rounds[0].ToggleCommand.Execute(null);
        view.CollapseAllCommand.Execute(null);

        Assert.That(view.Rounds.Select(round => round.IsOpen), Is.EqualTo(new[] { true, true }));
        Assert.That(Bym().Rounds[0].IsOpen, Is.True, "Collapse all keeps round 1's own entry, so the next open matches the screen");
    }

    [Test]
    public void ABox_HasItsKindsTitleBar_WithTheKindsMeaningInItsHover()
    {
        PieceNodeViewModel spec = Box(Bym(), Spec1);

        Assert.That((spec.KindLabel, spec.KindBrushKey, spec.Title), Is.EqualTo(("✎ Spec", "KindSpecBrush", "Specify the BuildYourMarket MCP server")));
        Assert.That(spec.KindToolTip, Does.Contain("hands the building on").And.EndWith("Worked out by Theseus from the pipeline and branch."));
    }

    [Test]
    public void TheGateDiamond_SitsAfterSpec_PassedWaitingOrNotReached_AndFreeformHasNone()
    {
        ProjectViewModel view = Bym();
        PieceNodeViewModel w1 = Box(view, "bym-mcp-identity");
        PieceNodeViewModel w7 = Box(view, "bym-mcp-gui-search-reads");

        Assert.That(w1.StripItems[2], Is.InstanceOf<GateMarkViewModel>(), "between Spec and Plan");
        Assert.That((w1.Gate!.Mark, w1.Gate.ToolTip), Is.EqualTo(("◆", "Passed: you accepted the spec " + DateTimeOffset.UnixEpoch.ToLocalTime().ToString("d MMM"))));
        Assert.That((w7.Gate!.Mark, w7.Gate.IsWaiting, w7.Gate.ToolTip), Is.EqualTo(("◇", true, "Waiting for you to accept the spec")));
        Assert.That(Box(view, "bym-mcp-preconditions").Gate, Is.Null);
    }

    [Test]
    public void AFoldedBox_ShowsOneAction_ItsStatuses()
    {
        ProjectViewModel view = Bym();

        Assert.That(Box(view, "bym-mcp-gui-search-reads").PrimaryAction?.Label, Does.StartWith("⧉ Focus"), "its session asks: answer it there");
        Assert.That(Box(view, Spec2).Status.State, Is.Not.EqualTo(StageNodeState.Stuck), "a spec kept outside its records is not Stuck");
        Assert.That(Box(view, Spec2).Gate!.ToolTip, Does.StartWith("Not passed here: no spec.md in its records"));
        Assert.That(Box(view, "bym-mcp-identity").PrimaryAction?.Label, Is.EqualTo("Check it now"),
            "Theseus starts its check by itself, and Check it now is there for the owner who will not wait (Nigel, 2026-11-28)");
        Assert.That(Box(view, "bym-mcp-preconditions").HasPrimaryAction, Is.False, "answered: nothing for you");
    }
}
