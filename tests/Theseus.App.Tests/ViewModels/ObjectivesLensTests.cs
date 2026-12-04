using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Model.Settings;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ClarityFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The objectives lens is the main view: a project opens on it unless a choice is remembered, and
/// every phase and objective carries a rolled-up mark with who is working on it and the three answers in its hover.
/// </summary>
[TestFixture]
public class ObjectivesLensTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private ProjectViewModel Bym(MemorySettingsStore settings) =>
        ProjectViewModel.Build(WriteBym(_folder), BymPieces(_folder), ProjectViewFixtures.LinksOn(BymLinks(), BymBoard()), [], settings,
            new ProjectViews(_folder).Actions);

    [Test]
    public void AProject_OpensOnTheObjectivesLens_UnlessAChoiceIsRemembered()
    {
        Assert.That(Bym(new MemorySettingsStore()).IsGroupedByObjectives, Is.True);

        MemorySettingsStore remembered = new MemorySettingsStore();
        remembered.Write(remembered.Read() with
        {
            ProjectGrouping = new Dictionary<string, ProjectViewGrouping> { [ClarityFixtures.Bym] = ProjectViewGrouping.Flow },
        });

        Assert.That(Bym(remembered).IsGroupedByFlow, Is.True);
    }

    [Test]
    public void EachObjective_ShowsTheStateProjectMdWritesInItsHeading_NotOneWorkedOut()
    {
        ProjectFile file = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 1: S (Under way)\n\n"
            + "### Objective 1.1: Built (Done)\n- [x] One.\n\n**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n\n"
            + "### Objective 1.2: Planned (Later)\n- [x] One.\n\n**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;

        Assert.That(Rollup.Of(file.Objectives[0], [], []).Word, Is.EqualTo("Done"));
        Assert.That(Rollup.Of(file.Objectives[1], [], []).Word, Is.EqualTo("Later"), "every criterion ticked does not make it Done");
    }

    [Test]
    public void AnObjectivesMark_NamesWhoIsWorkingOnIt_AndItsHoverGivesTheThreeAnswers()
    {
        ObjectiveHeadingViewModel heading = Bym(new MemorySettingsStore()).AllObjectives.Single(each => each.Objective?.Number == "1.4");

        Assert.That(heading.RollupText, Does.Contain("BYM MCP W4 - MCP host and staff plugin"), "W4's session is busy");
        Assert.That(heading.Rollup!.ToolTip, Does.Contain("is working on it"));
    }

    [Test]
    public void APhase_WaitsForYou_WhenOneOfItsObjectivesDoes()
    {
        IReadOnlyList<PhaseHeadingViewModel> phases = Bym(new MemorySettingsStore()).Phases;

        Assert.That(phases[1].Rollup.IsWaitingForYou, Is.True);
        Assert.That(phases[1].RollupText, Does.StartWith("◆ Waiting for you"));
    }

    [Test]
    public void TheWhoOfAMark_IsCappedAtTwoNames()
    {
        Rollup rollup = new Rollup(PlanState.UnderWay, false, ["A", "B", "C", "D"], []);

        Assert.That(rollup.Who, Is.EqualTo("A, B and 2 more"));
    }

    [Test]
    public void AnOwnersWaitingLine_MakesItsObjectiveWaitForYou()
    {
        ProjectFile file = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 0: S\n\n### Objective 0.1: O\n"
            + "- [x] One.\n- [ ] Two.\n      Waiting: owner: install the guard\n\n**Pipeline:** freeform\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;

        // The mark comes from Waits for you, the one source, so an ask on someone else or in a later phase marks nothing.
        Assert.That(Rollup.Of(file.Objectives[0], [], ProjectOverview.For(file, [], [], [], 0).Waits).IsWaitingForYou, Is.True);
    }

    [Test]
    public void AMetObjective_WithSomethingStillWaiting_SaysWaitingForYou()
    {
        // Review of item 6, finding 1: "✓ Met" above an orange list of things to do said two opposite things.
        ProjectFile file = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 0: S\n\n### Objective 0.1: O\n"
            + "- [x] One.\n\n**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;
        PieceOfWork piece = ProjectViewFixtures.OnePiece(_folder, "feature", ProjectViewFixtures.Files("spec.md"), accepted: true);
        WaitItem confirm = new(WaitKind.ConfirmReport, "It reported back.", [piece.Name]);

        Assert.That(Rollup.Of(file.Objectives[0], [piece], [confirm]).IsWaitingForYou, Is.True);
    }

    [Test]
    public void AnObjectivesCount_SaysItCountsCriteriaMet_AndTheCriteriaAreListedUnderIt()
    {
        // Nigel, 2026-11-23: "1.4 says waiting for you 6/8 ... I have no idea what the 6/8 are."
        ObjectiveHeadingViewModel heading = Bym(new MemorySettingsStore()).AllObjectives.Single(each => each.Objective?.Number == "1.10");

        Assert.Multiple(() =>
        {
            Assert.That(heading.CriteriaText, Is.EqualTo($"{heading.Objective!.TickedCount} of {heading.Objective.Criteria.Count} criteria met"));
            Assert.That(heading.Criteria.Select(criterion => criterion.Text), Is.EqualTo(heading.Objective.Criteria.Select(criterion => criterion.Text)));
            Assert.That(heading.ShowsCriteria, Is.True, "listed under the open heading, not only in Properties");
            Assert.That(heading.Criteria.Select(criterion => criterion.AccessibleName), Has.All.StartWith("Met: ").Or.StartWith("Not met: "));
        });
    }

    [Test]
    public void ACriterionWaitingOnSomeone_SaysOnWhom()
    {
        ProjectFile file = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 0: S\n\n### Objective 0.1: O\n"
            + "- [x] One.\n- [ ] Two.\n      Waiting: owner: install the guard\n\n**Pipeline:** freeform\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;

        IReadOnlyList<CriterionViewModel> criteria = CriterionViewModel.Of(file.Objectives[0], null);

        Assert.Multiple(() =>
        {
            Assert.That(criteria[0].Waiting, Is.Empty);
            Assert.That(criteria[1].Waiting, Is.EqualTo("Waiting for you: install the guard"));
        });
    }

    [Test]
    public void ACriterionWaitingOnTheOwnerAndOnWork_SaysEachApart()
    {
        ProjectFile file = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 0: S\n\n### Objective 0.1: O\n"
            + "- [ ] One.\n      Waiting: owner: name the agent; work: the audit store; work: the staff bound\n\n**Pipeline:** freeform\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;

        Assert.That(CriterionViewModel.Of(file.Objectives[0], null)[0].Waiting,
            Is.EqualTo("Waiting for you: name the agent; Waiting on work: the audit store; the staff bound"));
    }
}
