using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// A project's changes: ticking a criterion, adding an objective, recording a round, setting criteria and setting what a
/// criterion waits on each check their rule on <see cref="Project"/> and either make the change or say why not.
/// </summary>
[TestFixture]
public class ProjectChangesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    private static string Text(string decisions = "") =>
        TestProjectsFolder.ProjectText("P", body: "## Phase 0: Start\n\n"
            + "### Objective 0.1: Build it\n- [ ] One.\n- [x] Two.\n\n**Pipeline:** feature\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| card | build-it | owner/build-it | r |\n\n"
            + "## Phase 1: Ship\n\n"
            + "### Objective 1.1: Ship it\n- [ ] Shipped.\n\n**Pipeline:** freeform\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| other | ship | none | r |\n" + decisions);

    private static Project P(string? text = null) => new Project("p", text ?? Text());

    private static ProjectRefusal? RefusalOf<T>(ProjectDecision<T> decision)
        where T : class => decision.Refusal;

    [Test]
    public void FromText_ATextThatDoesNotRead_IsRefused_DoesNotRead()
    {
        ProjectEditRefusedException refused = Assert.Throws<ProjectEditRefusedException>(() => new Project("p", "no title here"))!;

        Assert.That(refused.Refusal!.Kind, Is.EqualTo(ProjectRefusalKind.DoesNotRead));
    }

    [Test]
    public void TickCriterion_WithEvidence_IsMade_AndAnUntick_KeepsNoEvidence()
    {
        Assert.That(P().TickCriterion("0.1", 0, "One.", true, " review.md ").Change,
            Is.EqualTo(new CriterionTick("0.1", 0, "One.", true, "review.md")));
        Assert.That(P().TickCriterion("0.1", 1, "Two.", false, "review.md").Change,
            Is.EqualTo(new CriterionTick("0.1", 1, "Two.", false, null)));
    }

    [Test]
    public void TickCriterion_WithNoEvidence_IsRefused_NeedsEvidence()
    {
        Assert.That(RefusalOf(P().TickCriterion("0.1", 0, "One.", true, " ")), Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NeedsEvidence)));
    }

    [Test]
    public void TickCriterion_ACriterionThatNoLongerReadsAsShown_IsRefused_ChangedSince()
    {
        ProjectRefusal expected = new ProjectRefusal(ProjectRefusalKind.ChangedSince) { Objective = "0.1", Criterion = 1, Text = "Something else." };

        Assert.That(RefusalOf(P().TickCriterion("0.1", 0, "Something else.", true, "x")), Is.EqualTo(expected));
        Assert.That(RefusalOf(P().TickCriterion("0.1", 5, "One.", true, "x"))!.Kind, Is.EqualTo(ProjectRefusalKind.ChangedSince), "no criterion there");
    }

    [Test]
    public void TickCriterion_OnAnObjectiveTheProjectDoesNotHave_IsRefused_NoSuchObjective()
    {
        Assert.That(RefusalOf(P().TickCriterion("9.9", 0, "One.", true, "x")),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = "9.9" }));
    }

    [Test]
    public void AddObjective_ToAPhaseItHas_IsMade_WithItsWaitsOnWork()
    {
        ObjectiveAddition added = P().AddObjective(0, "Check it", ["Checked.", "Recorded."], ["work: the run", ""], "0.1", PipelineKind.Bug,
            PlanState.UnderWay).Change!;

        Assert.That((added.Phase, added.Title, added.After, added.Pipeline, added.State), Is.EqualTo((0, "Check it", "0.1", PipelineKind.Bug, PlanState.UnderWay)));
        Assert.That(added.Waits, Is.EqualTo(new[] { new CriterionWaiting(false, "the run"), null }));
    }

    [Test]
    public void AddObjective_ToAPhaseTheProjectDoesNotHave_IsRefused_NoSuchPhase()
    {
        Assert.That(RefusalOf(P().AddObjective(7, "X", ["Y."])), Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoSuchPhase) { Phase = 7 }));
    }

    [Test]
    public void AddObjective_AfterAnObjectiveOfAnotherPhase_IsRefused_NotInPhase()
    {
        Assert.That(RefusalOf(P().AddObjective(1, "X", ["Y."], after: "0.1")),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NotInPhase) { Objective = "0.1", Phase = 1 }));
    }

    [Test]
    public void AddObjective_AfterAnObjectiveTheProjectDoesNotHave_IsRefused_NoSuchObjective()
    {
        Assert.That(RefusalOf(P().AddObjective(0, "X", ["Y."], after: "0.7")),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = "0.7" }));
    }

    [Test]
    public void AddObjective_WithMoreWaitsThanCriteria_IsRefused_MoreWaitsThanCriteria()
    {
        Assert.That(RefusalOf(P().AddObjective(0, "X", ["Y."], ["", "work: z"])), Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.MoreWaitsThanCriteria)));
    }

    [Test]
    public void AWaitingEntry_OnAPerson_IsRefused_WaitsOnAPerson_AndOneThatIsNoWait_NotAWait()
    {
        Assert.That(RefusalOf(P().AddObjective(0, "X", ["Y."], ["owner: approve it"])),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.WaitsOnAPerson) { Text = "owner: approve it" }));
        Assert.That(RefusalOf(P().SetCriteria("0.1", ["Five."], ["later"])),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NotAWait) { Text = "later" }));
    }

    [Test]
    public void SetCriteria_NewOnes_AreMade_WithTheirWaits()
    {
        CriteriaAddition added = P().SetCriteria("0.1", ["Three.", "Four."], ["", "work: the list"]).Change!;

        Assert.That((added.Objective, added.Criteria), Is.EqualTo(("0.1", new[] { "Three.", "Four." })));
        Assert.That(added.Waits, Is.EqualTo(new[] { null, new CriterionWaiting(false, "the list") }));
    }

    [Test]
    public void SetCriteria_WithNone_IsRefused_NoCriteria()
    {
        Assert.That(RefusalOf(P().SetCriteria("0.1", [])), Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoCriteria)));
    }

    [Test]
    public void SetCriteria_ACriterionTheObjectiveHas_OrOneGivenTwice_IsRefused_CriterionTwice()
    {
        Assert.That(RefusalOf(P().SetCriteria("0.1", [" One. "])),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.CriterionTwice) { Objective = "0.1", Text = "One." }));
        Assert.That(RefusalOf(P().SetCriteria("0.1", ["Six.", "Six."])),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.CriterionTwice) { Objective = "0.1", Text = "Six." }));
    }

    [Test]
    public void SetCriteria_OnAnObjectiveTheProjectDoesNotHave_IsRefused_NoSuchObjective()
    {
        Assert.That(RefusalOf(P().SetCriteria("4.2", ["Six."])), Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = "4.2" }));
    }

    [Test]
    public void RecordRound_NamingObjectivesItHas_IsMade()
    {
        RoundRecord round = new RoundRecord("Second", "Asked for more", "Owner", Today, ["0.1", "1.1"]);

        Assert.That(P().RecordRound(round).Change, Is.SameAs(round));
    }

    [Test]
    public void RecordRound_NamingNoObjective_IsRefused_NoObjectivesNamed()
    {
        Assert.That(RefusalOf(P().RecordRound(new RoundRecord("Second", "Why", "Owner", Today, []))),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoObjectivesNamed)));
    }

    [Test]
    public void RecordRound_NamingAnObjectiveTheProjectDoesNotHave_IsRefused_NoSuchObjective()
    {
        Assert.That(RefusalOf(P().RecordRound(new RoundRecord("Second", "Why", "Owner", Today, ["0.1", "9.9"]))),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = "9.9" }));
    }

    [Test]
    public void SetWaiting_OnTheOwner_WithAQuestionAndItsAnswers_IsMade_InTheFilesWords()
    {
        WaitingChange change = P().SetWaiting("0.1", 0, "One.", new WaitingRequest("Owner", null, "Merge it now?", ["Merge it", " Hold it ", ""])).Change!;

        Assert.That((change.Who, change.What, change.Note), Is.EqualTo(("owner", "Merge it now? [Merge it | Hold it]", "owner: Merge it now? [Merge it | Hold it]")));
    }

    [Test]
    public void SetWaiting_OnWork_OrSomeoneNamed_OrNoOne_IsMade()
    {
        Assert.That(P().SetWaiting("0.1", 0, "One.", new WaitingRequest("work", "the checks in QA")).Change!.Note, Is.EqualTo("work: the checks in QA"));
        Assert.That(P().SetWaiting("0.1", 0, "One.", new WaitingRequest("the gateway team", null, "Do they stand?", ["Yes", "No"])).Change!.Note,
            Is.EqualTo("on the gateway team: Do they stand? [Yes | No]"));
        Assert.That(P().SetWaiting("0.1", 1, "Two.", new WaitingRequest("NONE", null)).Change!.IsNone, Is.True, "a ticked criterion may wait on no one");
    }

    [Test]
    public void SetWaiting_OnAWhomTheFileCannotHold_OrWorkWithoutWhat_IsRefused_NotAWho()
    {
        ProjectRefusal notAWho = new ProjectRefusal(ProjectRefusalKind.NotAWho);

        Assert.That(RefusalOf(P().SetWaiting("0.1", 0, "One.", new WaitingRequest("Owner: team", null, "Q?", ["A", "B"]))), Is.EqualTo(notAWho));
        Assert.That(RefusalOf(P().SetWaiting("0.1", 0, "One.", new WaitingRequest(new string('a', WaitingAsk.LongestWho + 1), null, "Q?", ["A", "B"]))),
            Is.EqualTo(notAWho));
        Assert.That(RefusalOf(P().SetWaiting("0.1", 0, "One.", new WaitingRequest("work", null))), Is.EqualTo(notAWho));
        Assert.That(RefusalOf(P().SetWaiting("0.1", 0, "One.", new WaitingRequest(null, "x"))), Is.EqualTo(notAWho));
    }

    [Test]
    public void SetWaiting_OnATickedCriterion_IsRefused_Ticked()
    {
        Assert.That(RefusalOf(P().SetWaiting("0.1", 1, "Two.", new WaitingRequest("work", "x"))),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.Ticked) { Objective = "0.1", Criterion = 2 }));
    }

    [Test]
    public void SetWaiting_OnAnObjectiveTheProjectDoesNotHave_IsRefused_NoSuchObjective()
    {
        Assert.That(RefusalOf(P().SetWaiting("9.9", 0, "One.", new WaitingRequest("work", "x"))),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = "9.9" }));
    }

    [Test]
    public void SetWaiting_OnACriterionThatNoLongerReadsAsShown_IsRefused_ChangedSince()
    {
        Assert.That(RefusalOf(P().SetWaiting("0.1", 0, "Uno.", new WaitingRequest("work", "x")))!.Kind, Is.EqualTo(ProjectRefusalKind.ChangedSince));
    }

    [TestCase(null, new[] { "A", "B" }, TestName = "SetWaiting_OnAPerson_WithNoQuestion_IsRefused_NotAQuestion")]
    [TestCase("A night to run it", new[] { "A", "B" }, TestName = "SetWaiting_OnAPerson_WithATopic_IsRefused_NotAQuestion")]
    [TestCase("Which night?", new[] { "Tonight" }, TestName = "SetWaiting_OnAPerson_WithOneAnswer_IsRefused_NotAQuestion")]
    [TestCase("Which night?", new[] { "A", "B", "C", "D", "E" }, TestName = "SetWaiting_OnAPerson_WithFiveAnswers_IsRefused_NotAQuestion")]
    [TestCase("Which night?", new[] { "A | B", "C" }, TestName = "SetWaiting_OnAPerson_WithABarInAnAnswer_IsRefused_NotAQuestion")]
    [TestCase("Which [night]?", new[] { "A", "B" }, TestName = "SetWaiting_OnAPerson_WithABracketInTheQuestion_IsRefused_NotAQuestion")]
    public void SetWaiting_OnAPerson_WithAQuestionThatCannotBeAsked_IsRefused_NotAQuestion(string? question, string[] options)
    {
        Assert.That(RefusalOf(P().SetWaiting("0.1", 0, "One.", new WaitingRequest("owner", null, question, options))),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.NotAQuestion)));
    }

    [Test]
    public void SetWaiting_AQuestionTheOwnerHasAnswered_IsRefused_AlreadyAnswered_WithHisAnswer()
    {
        string answered = ProjectFileEditor.AddDecision(Text(), Today, "Answered: Which night can it run? → Tonight", "owner");

        Assert.That(RefusalOf(P(answered).SetWaiting("0.1", 0, "One.", new WaitingRequest("owner", null, "Which night can it run?", ["Tonight", "Tomorrow"]))),
            Is.EqualTo(new ProjectRefusal(ProjectRefusalKind.AlreadyAnswered) { Text = "Which night can it run?", Answer = "Tonight" }));
    }

    [Test]
    public void EveryRefusal_HasItsWords()
    {
        Assert.That(Enum.GetValues<ProjectRefusalKind>().Select(kind => new ProjectRefusalWords(new ProjectRefusal(kind)).Text), Has.All.Not.Empty);
    }
}
