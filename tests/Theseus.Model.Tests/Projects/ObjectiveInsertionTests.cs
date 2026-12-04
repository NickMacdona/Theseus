using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// Adding work where it belongs: an objective added after another takes the next number, and every later objective of
/// the phase moves down one, with the references to it in the lines Theseus writes; prose is left as written.
/// </summary>
[TestFixture]
public class ObjectiveInsertionTests
{
    private const string Table = "**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n";

    private static readonly string File = TestProjectsFolder.ProjectText("P", body:
        "## Rounds\n\n| Round | Name | Began | Why | By |\n|---|---|---|---|---|\n| 1 | First | 2026-11-01 | Start | owner |\n"
        + "| 2 | Second | 2026-11-20 | 4.2 grew | owner |\n\n"
        + "## Phase 4: Easy (Next)\n\n"
        + "### Objective 4.1: Plan (Under way)\n- [ ] One.\n\n" + Table + "\n"
        + "### Objective 4.2: Review (Next)\n**Round:** 2\n- [ ] Two.\n      Waiting: work: 4.3 built first\n\n" + Table + "\n"
        + "### Objective 4.3: Reports (Next)\n\nProse naming 4.2 stays.\n\n- [x] Three.\n      Evidence: 4.3 report, as 4.2 asked\n\n" + Table + "\n"
        + "## Phase 5: Later (Later)\n\n### Objective 5.1: More (Later)\n- [ ] Four.\n\n" + Table);

    private static ProjectFile Read(string text) =>
        ProjectFileReader.Read("p", text).File ?? throw new AssertionException(ProjectFileReader.Read("p", text).Reason ?? "unreadable");

    [Test]
    public void AnObjectiveAddedAfterAnother_TakesTheNextNumber_AndTheRestMoveDownOne()
    {
        AddedObjective added = ProjectFileEditor.AddObjective(File, 4, "Checks", ["Checked."], after: "4.1");
        ProjectFile file = Read(added.Text);

        Assert.That(added.Number, Is.EqualTo("4.2"));
        Assert.That(added.Moved, Is.EqualTo("4.2 to 4.3, 4.3 to 4.4"));
        Assert.That(file.Phases.Single(phase => phase.Number == 4).Objectives.Select(objective => (objective.Number, objective.Title)),
            Is.EqualTo(new[] { ("4.1", "Plan"), ("4.2", "Checks"), ("4.3", "Review"), ("4.4", "Reports") }));
        Assert.That(file.Objectives.Single(objective => objective.Number == "5.1").Title, Is.EqualTo("More"), "another phase is untouched");
    }

    [Test]
    public void AMovedObjective_KeepsItsStateRoundAndNotes_WithTheirReferencesRenumbered()
    {
        string text = ProjectFileEditor.AddObjective(File, 4, "Checks", ["Checked."], after: "4.1").Text;
        ProjectFile file = Read(text);
        ProjectObjective review = file.Objectives.Single(objective => objective.Number == "4.3");

        Assert.That((review.State, review.Round), Is.EqualTo((PlanState.Next, 2)));
        Assert.That(text, Does.Contain("Waiting: work: 4.4 built first"));
        Assert.That(text, Does.Contain("Evidence: 4.4 report, as 4.3 asked"));
        Assert.That(text, Does.Contain("| 2 | Second | 2026-11-20 | 4.3 grew | owner |"));
        Assert.That(text, Does.Contain("Prose naming 4.2 stays."), "prose is the owner's");
    }

    [Test]
    public void TheNewObjective_TakesNextInAPhaseThatIsNotLater_AndLaterInOneThatIs()
    {
        ProjectFile file = Read(ProjectFileEditor.AddObjective(ProjectFileEditor.AddObjective(File, 4, "Checks", ["Checked."], after: "4.1").Text,
            5, "Even more", ["More."]).Text);

        Assert.That(file.Objectives.Single(objective => objective.Title == "Checks").State, Is.EqualTo(PlanState.Next));
        Assert.That(file.Objectives.Single(objective => objective.Title == "Even more").State, Is.EqualTo(PlanState.Later));
    }

    [Test]
    public void AddedAfterTheLastObjective_NothingMoves()
    {
        AddedObjective added = ProjectFileEditor.AddObjective(File, 4, "Last", ["Done."], after: "4.3");

        Assert.That((added.Number, added.Moved), Is.EqualTo(("4.4", string.Empty)));
        Assert.That(Read(added.Text).Objectives.Select(objective => objective.Number), Is.EqualTo(new[] { "4.1", "4.2", "4.3", "4.4", "5.1" }));
    }

    [Test]
    public void AfterAnObjectiveThatIsNotInThePhase_IsRefused()
    {
        Assert.That(() => ProjectFileEditor.AddObjective(File, 5, "Wrong", ["No."], after: "4.1"),
            Throws.TypeOf<ProjectEditRefusedException>().With.Message.Contains("not in phase 5"));
    }

    [Test]
    public void RenamingAnObjective_KeepsItsState()
    {
        ProjectFile file = Read(ProjectFileEditor.RenameObjective(File, "4.1", "The plan reads top to bottom"));

        Assert.That((file.Objectives[0].Title, file.Objectives[0].State), Is.EqualTo(("The plan reads top to bottom", PlanState.UnderWay)));
    }
}
