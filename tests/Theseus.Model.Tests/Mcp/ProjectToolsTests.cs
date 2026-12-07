using System.Text.Json.Nodes;
using Theseus.Model.Mcp;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Sessions;

namespace Theseus.Tests.Mcp;

/// <summary>
/// now_at and the tools that write project.md (1.1f E24, B9, E30a; brief, PR 2): each validates, refuses a stale file
/// with its reason, and writes only what the reader reads.
/// </summary>
[TestFixture]
public class ProjectToolsTests
{
    private const string Project = "p";

    private static readonly DateTimeOffset Now = new(2026, 11, 22, 10, 0, 0, TimeSpan.Zero);

    private TestProjectsFolder _folder = null!;
    private StageReportBook _book = null!;
    private ProjectTools _tools = null!;
    private McpSession _session = null!;

    private static string Text =>
        TestProjectsFolder.ProjectText("P", body: "## Acceptance criteria\n\n- [ ] Overall.\n\n## Phase 0: Start\n\n"
            + "### Objective 0.1: Build it\n- [ ] One.\n- [ ] Two.\n\n**Pipeline:** feature\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| card | build-it | owner/build-it | r |\n\n"
            + "### Objective 0.2: Look into it\n- [ ] Found.\n\n**Pipeline:** freeform\n"
            + "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| other | look | none | r |\n");

    private ProjectFileReading? ReadingOf(string name) =>
        new ProjectFileRepository().ReadAll(_folder.Folder).SingleOrDefault(reading => reading.Name == name);

    private string WriteDirectly(string project, Func<string, string> edit) =>
        new ProjectFileRepository().Apply(ReadingOf(project) ?? throw new ProjectEditRefusedException($"{project} does not read"), edit);

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _folder.Write($"{Project}/project.md", Text);
        _book = new StageReportBook(Path.Combine(_folder.Folder, "stage-skips.json"));
        _session = new McpSession("s1", "card", "Card");
        _tools = new ProjectTools(key => ProjectMembers.From(new ProjectFileRepository().ReadAll(_folder.Folder)).Of(key),
            ReadingOf, _book, () => Now, TimeZoneInfo.Utc, WriteDirectly);
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private ProjectToolOutcome Call(string tool, JsonObject arguments, McpSession? session = null) =>
        _tools.Call(tool, session ?? _session, arguments);

    private ProjectFile File() => ProjectViewFixtures.Read(_folder, Project).File!;

    [Test]
    public void NowAt_RecordsTheStageAndWhatTheSessionIsDoing()
    {
        ProjectToolOutcome outcome = Call("now_at", new JsonObject { ["stage"] = "Build", ["doing"] = "writing the reader" });

        Assert.That(outcome.IsError, Is.False, outcome.Text);
        Assert.That(_book.NowAtOf("card"), Is.EqualTo(new SessionStageReport(PipelineStage.Implement, "writing the reader", Now)));
    }

    [Test]
    public void NowAt_RefusesAStageThePieceDoesNotHave_NamingItsStages()
    {
        ProjectToolOutcome outcome = Call("now_at", new JsonObject { ["stage"] = "Reproduce", ["doing"] = "x" });

        Assert.That(outcome.IsError, Is.False, "Reproduce names Research, which a feature has");
        Assert.That(Call("now_at", new JsonObject { ["stage"] = "Dance", ["doing"] = "x" }).Text,
            Does.Contain("Its stages are Research, Spec, Plan, Build, Verify, Review, Lessons"));
    }

    [Test]
    public void NowAt_TakesADoingUnder80Characters_AndRefuses80()
    {
        Assert.That(Call("now_at", new JsonObject { ["stage"] = "Plan", ["doing"] = new string('x', 80) }).IsError, Is.True);
        Assert.That(_book.NowAtOf("card"), Is.Null);
        Assert.That(Call("now_at", new JsonObject { ["stage"] = "Plan", ["doing"] = new string('x', 79) }).IsError, Is.False);
    }

    [TestCase("Spec")]
    [TestCase("Verify")]
    public void NowAt_RefusesASkipOfTheSpecGateOrTheCheck_AndKeepsNothing(string stage)
    {
        ProjectToolOutcome outcome = Call("now_at", new JsonObject { ["stage"] = stage, ["doing"] = "skipped: not needed" });

        Assert.That(outcome.IsError, Is.True);
        Assert.That(outcome.Text, Does.Contain("cannot be skipped"));
        Assert.That(_book.SkipsOf(Project, "build-it"), Is.Empty);
    }

    [Test]
    public void TheToolsWrite_ThroughTheWriterTheyAreGiven()
    {
        List<string> written = new List<string>();
        ProjectTools tools = new ProjectTools(_ => new ProjectMember(Project, "build-it"), _ => ProjectViewFixtures.Read(_folder, Project), _book,
            () => Now, TimeZoneInfo.Utc, (project, edit) =>
            {
                written.Add(project);

                return edit(Text);
            });

        tools.Call("record_decision", _session, new JsonObject { ["decision"] = "x", ["by"] = "Nigel" });

        Assert.That(written, Is.EqualTo(new[] { Project }));
        Assert.That(System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md"), Is.EqualTo(Text), "the writer, not the tool, writes");
    }

    [Test]
    public void AWriteThatFails_IsRefusedWithItsReason()
    {
        ProjectTools tools = new ProjectTools(_ => new ProjectMember(Project, "build-it"), _ => ProjectViewFixtures.Read(_folder, Project), _book,
            () => Now, TimeZoneInfo.Utc, (_, _) => throw new IOException("the file is locked"));

        ProjectToolOutcome outcome = tools.Call("record_decision", _session, new JsonObject { ["decision"] = "x", ["by"] = "Nigel" });

        Assert.That((outcome.IsError, outcome.Text), Is.EqualTo((true, "Refused: the file could not be written (the file is locked).")));
    }

    [Test]
    public void UntickingACriterion_TakesItsEvidenceAway_AndAWaitingNoteIsRefusedOnATick()
    {
        JsonObject Tick(bool ticked) => new()
        {
            ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "One.", ["ticked"] = ticked, ["evidence"] = "review.md",
        };

        Call("tick_criterion", Tick(true));
        Assert.That(Call("set_waiting", new JsonObject
        {
            ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "One.", ["who"] = "owner", ["what"] = "x",
        }).Text, Does.Contain("is ticked"));

        Call("tick_criterion", Tick(false));
        Assert.That(File().Objectives[0].Criteria[0].Evidence, Is.Null);
    }

    [Test]
    public void EditsAfterAFinalLineWithNoNewline_NeverJoinIt()
    {
        string bare = TestProjectsFolder.ProjectText("P", body: "## Phase 0: Start\n\n### Objective 0.1: Build it\n- [ ] Last.\n\n"
            + "**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| card | build-it | owner/b | r |\n\n"
            + "## Decisions\n\n| Date | Decision | By |\n|---|---|---|\n| 2026-11-01 | a | Nigel |");

        string decided = ProjectFileEditor.AddDecision(bare, new DateOnly(2026, 11, 22), "b", "Ana");

        Assert.That(decided, Does.EndWith("| 2026-11-01 | a | Nigel |\n| 2026-11-22 | b | Ana |"));

        string criterionLast = bare[..bare.IndexOf("\n\n**Pipeline:**", StringComparison.Ordinal)];
        string noted = ProjectFileEditor.SetCriterionNote(criterionLast + "\n\n**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|",
            "0.1", 0, "Last.", CriterionWaiting.Label, "owner: x");

        Assert.That(ProjectFileReader.Read("p", noted).File!.Objectives[0].Criteria[0].Waiting, Is.EqualTo(new CriterionWaiting(true, "x")));
    }

    [Test]
    public void AddRound_PutsTheRoundLineUnderTheRealHeading_NotAFencedExample()
    {
        string text = TestProjectsFolder.ProjectText("P", body: "An example:\n\n```\n### Objective 0.1: Example\n```\n\n## Phase 0: Start\n\n"
            + "### Objective 0.1: Build it\n- [ ] One.\n\n**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n");

        (string? edited, int _) = ProjectFileEditor.AddRound(text, "Two", "why", "Nigel", new DateOnly(2026, 11, 22), ["0.1"]);

        Assert.That(edited, Does.Contain("```\n### Objective 0.1: Example\n```"));
        Assert.That(ProjectFileReader.Read("p", edited).File!.Objectives[0].Round, Is.EqualTo(2));
    }

    [Test]
    public void NowAt_ForAFreeformPiece_TakesOnlyWork()
    {
        McpSession other = new McpSession("s2", "other", "Other");

        Assert.That(Call("now_at", new JsonObject { ["stage"] = "Work", ["doing"] = "inventory" }, other).IsError, Is.False);
        Assert.That(Call("now_at", new JsonObject { ["stage"] = "Plan", ["doing"] = "x" }, other).Text, Does.Contain("its one stage is Work"));
    }

    [Test]
    public void NowAt_Skipped_KeepsTheSkipWithItsReason_AcrossARestart()
    {
        Call("now_at", new JsonObject { ["stage"] = "Research", ["doing"] = "skipped: the 1.1d research holds" });

        StageReportBook reopened = new StageReportBook(Path.Combine(_folder.Folder, "stage-skips.json"));

        Assert.That(reopened.SkipsOf(Project, "build-it"), Is.EquivalentTo(new Dictionary<PipelineStage, string>
        {
            [PipelineStage.Research] = "the 1.1d research holds",
        }));
        Assert.That(_book.NowAtOf("card"), Is.Null, "a skip is not what it is doing");
    }

    [Test]
    public void ACardInNoProject_IsRefused()
    {
        Assert.That(Call("now_at", new JsonObject { ["stage"] = "Plan", ["doing"] = "x" }, new McpSession("s3", "stranger", "S")).Text,
            Does.Contain("not in a project"));
    }

    [Test]
    public void RecordRound_MakesTheTableWithRound1_AndPutsARoundLineOnEachObjective()
    {
        ProjectToolOutcome outcome = Call("record_round", new JsonObject
        {
            ["name"] = "GUI parity",
            ["why"] = "Built from tickets, not the GUI",
            ["objectives"] = new JsonArray("0.2"),
        });
        ProjectFile file = File();

        Assert.That(outcome.IsError, Is.False, outcome.Text);
        Assert.That(file.RoundsTable.Select(round => (round.Number, round.Name, round.By)), Is.EqualTo(new[]
        {
            (1, "Round 1", "Owner"), (2, "GUI parity", "Owner"),
        }));
        Assert.That(file.RoundsTable[1].Began, Is.EqualTo(new DateOnly(2026, 11, 22)));
        Assert.That(file.Objectives.Select(objective => objective.Round), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md"),
            Does.Contain("## Acceptance criteria\n\n- [ ] Overall.\n\n## Rounds\n"), "after the Acceptance criteria section (B6)");
    }

    [Test]
    public void RecordRound_ASecondTime_AddsARow()
    {
        Call("record_round", new JsonObject { ["name"] = "Two", ["why"] = "a", ["objectives"] = new JsonArray("0.2") });
        Call("record_round", new JsonObject { ["name"] = "Three", ["why"] = "b", ["objectives"] = new JsonArray("0.1"), ["by"] = "Ana" });
        ProjectFile file = File();

        Assert.That(file.RoundsTable.Select(round => round.Name), Is.EqualTo(new[] { "Round 1", "Two", "Three" }));
        Assert.That(file.RoundsTable[2].By, Is.EqualTo("Ana"));
        Assert.That(file.Objectives.Select(objective => objective.Round), Is.EqualTo(new[] { 3, 2 }));
    }

    [Test]
    public void RecordRound_RefusesAnObjectiveTheFileDoesNotHave_AndWritesNothing()
    {
        ProjectToolOutcome outcome = Call("record_round", new JsonObject { ["name"] = "X", ["why"] = "y", ["objectives"] = new JsonArray("9.9") });

        Assert.That(outcome.IsError, Is.True);
        Assert.That(System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md"), Is.EqualTo(Text));
    }

    [Test]
    public void AnEdit_IsRefused_WhenTheFileChangedSinceTheseusReadIt()
    {
        ProjectFileReading stale = ProjectViewFixtures.Read(_folder, Project);
        ProjectTools tools = new ProjectTools(_ => new ProjectMember(Project, "build-it"), _ => stale, _book, () => Now, TimeZoneInfo.Utc,
            (_, edit) => new ProjectFileRepository().Apply(stale, edit));
        _folder.Write($"{Project}/project.md", Text + "\nA note.\n");

        ProjectToolOutcome outcome = tools.Call("record_decision", _session, new JsonObject { ["decision"] = "x", ["by"] = "Nigel" });

        Assert.That(outcome.IsError, Is.True);
        Assert.That(outcome.Text, Does.Contain("changed since Theseus read it"));
    }

    [Test]
    public void TickCriterion_TicksIt_AndKeepsTheEvidenceBesideIt()
    {
        ProjectToolOutcome outcome = Call("tick_criterion", new JsonObject
        {
            ["objective"] = "0.1",
            ["criterion"] = 2,
            ["text"] = "Two.",
            ["evidence"] = "evidence.md: 33 of 33 passed",
        });
        ProjectCriterion criterion = File().Objectives[0].Criteria[1];

        Assert.That(outcome.IsError, Is.False, outcome.Text);
        Assert.That((criterion.IsTicked, criterion.Text, criterion.Evidence), Is.EqualTo((true, "Two.", "evidence.md: 33 of 33 passed")));
    }

    [Test]
    public void TickCriterion_RefusesATickWithNoEvidence_AndTextThatNoLongerMatches()
    {
        Assert.That(Call("tick_criterion", new JsonObject { ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "One." }).Text,
            Does.Contain("needs its evidence"));
        Assert.That(Call("tick_criterion", new JsonObject
        {
            ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "Something else.", ["evidence"] = "x",
        }).Text, Does.Contain("no longer reads"));
    }

    [Test]
    public void AddObjective_AddsItWithItsPipelineCriteriaAndWaitingNotes()
    {
        ProjectToolOutcome outcome = Call("add_objective", new JsonObject
        {
            ["phase"] = 0,
            ["title"] = "Ship it",
            ["criteria"] = new JsonArray("Released.", "Announced."),
            ["pipeline"] = "feature",
            ["waiting"] = new JsonArray("work: the release built", ""),
        });
        ProjectObjective added = File().Objectives[^1];

        Assert.That(outcome.Text, Does.StartWith("Added objective 0.3: Ship it, at the end of phase 0.").And.Contain("say after which objective"));
        Assert.That((added.Number, added.Title, added.Pipelines.Single()), Is.EqualTo(("0.3", "Ship it", PipelineKind.Feature)));
        Assert.That(added.Criteria.Select(criterion => criterion.Waiting), Is.EqualTo(new[]
        {
            new CriterionWaiting(false, "the release built"), null,
        }));
    }

    [Test]
    public void AddObjective_After_InsertsItThere_RenumbersWhatFollows_AndRecordsTheMove()
    {
        ProjectToolOutcome outcome = Call("add_objective", new JsonObject
        {
            ["phase"] = 0, ["after"] = "0.1", ["title"] = "Check it", ["criteria"] = new JsonArray("Checked."), ["state"] = "Under way",
        });
        ProjectFile file = File();
        string text = System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md");

        Assert.That(outcome.Text, Is.EqualTo("Added objective 0.2: Check it, after 0.1. Renumbered 0.2 to 0.3, and recorded the move as a decision."));
        Assert.That(file.Objectives.Select(objective => (objective.Number, objective.Title)),
            Is.EqualTo(new[] { ("0.1", "Build it"), ("0.2", "Check it"), ("0.3", "Look into it") }));
        Assert.That(file.Objectives[1].State, Is.EqualTo(PlanState.UnderWay));
        Assert.That(text, Does.Contain("| 2026-11-22 | Objective 0.2, Check it, inserted after 0.1; renumbered 0.2 to 0.3 | card |"));
    }

    [Test]
    public void AddObjective_AfterAnObjectiveOfAnotherPhase_IsRefused()
    {
        ProjectToolOutcome refused = Call("add_objective", new JsonObject
        {
            ["phase"] = 1, ["after"] = "0.1", ["title"] = "Check it", ["criteria"] = new JsonArray("Checked."),
        });

        Assert.That(refused.IsError, Is.True);
        Assert.That(File().Objectives, Has.Count.EqualTo(2));
    }

    [Test]
    public void SetCriteria_WritesThemAfterTheOnesItHas_WithTheirWaitingNotes()
    {
        ProjectToolOutcome outcome = Call("set_criteria", new JsonObject
        {
            ["objective"] = "0.1",
            ["criteria"] = new JsonArray("Three.", "Four."),
            ["waiting"] = new JsonArray("", "work: the projects listed"),
        });
        IReadOnlyList<ProjectCriterion> criteria = File().Objectives[0].Criteria;

        Assert.That(outcome.Text, Is.EqualTo("Wrote criteria 3 to 4 of objective 0.1."));
        Assert.That(criteria.Select(criterion => criterion.Text), Is.EqualTo(new[] { "One.", "Two.", "Three.", "Four." }));
        Assert.That(criteria.Select(criterion => criterion.Waiting), Is.EqualTo(new[]
        {
            null, null, null, new CriterionWaiting(false, "the projects listed"),
        }));
    }

    [Test]
    public void ACriterionWrittenWithAWaitOnAPerson_IsRefused_AndPointedToSetWaiting()
    {
        ProjectToolOutcome refused = Call("add_objective", new JsonObject
        {
            ["phase"] = 0, ["title"] = "Ship it", ["criteria"] = new JsonArray("Released."), ["pipeline"] = "feature",
            ["waiting"] = new JsonArray("owner: approve the release"),
        });

        Assert.That(refused.Text, Does.Contain("waits on a person").And.Contain("set_waiting with the question and its options"));
        Assert.That(File().Objectives.Select(objective => objective.Title), Has.No.Member("Ship it"));
    }

    [Test]
    public void SetCriteria_IsRefusedWithItsReason_AndWritesNothing()
    {
        string before = System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md");

        Assert.That(Call("set_criteria", new JsonObject { ["objective"] = "0.1" }).Text, Does.Contain("needs the objective's number and its criteria"));
        Assert.That(Call("set_criteria", new JsonObject { ["objective"] = "0.1", ["criteria"] = new JsonArray("One.") }).Text,
            Is.EqualTo("Refused: objective 0.1 would have the criterion \"One.\" twice."));
        Assert.That(Call("set_criteria", new JsonObject
        {
            ["objective"] = "0.1", ["criteria"] = new JsonArray("Five."), ["waiting"] = new JsonArray("", "owner: x"),
        }).IsError, Is.True);
        Assert.That(Call("set_criteria", new JsonObject { ["objective"] = "0.1", ["criteria"] = new JsonArray("Five."), ["waiting"] = new JsonArray("later") })
            .Text, Does.Contain("is not 'work: <what>'"));
        Assert.That(System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md"), Is.EqualTo(before));
    }

    [Test]
    public void RecordDecision_AppendsADatedRow_MakingTheTableWhenThereIsNone()
    {
        Call("record_decision", new JsonObject { ["decision"] = "Rounds are recorded by tool", ["by"] = "Nigel" });
        Call("record_decision", new JsonObject { ["decision"] = "A second | with a bar", ["by"] = "Ana" });
        string text = System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md");

        Assert.That(text, Does.EndWith("## Decisions\n\n| Date | Decision | By |\n|---|---|---|\n"
                                       + "| 2026-11-22 | Rounds are recorded by tool | Nigel |\n| 2026-11-22 | A second / with a bar | Ana |\n"));
        Assert.That(File().FirstDecision, Is.EqualTo(new DateOnly(2026, 11, 22)));
    }

    [Test]
    public void SetWaiting_WritesTheOwnerForm_ReplacesIt_AndRemovesIt()
    {
        JsonObject Args(string who, string? what) => new()
        {
            ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "One.", ["who"] = who, ["what"] = what,
        };

        Call("set_waiting", Ask("owner", "Merge pull request 42 now?", "Merge it", "Hold it for review"));
        Assert.That(File().Objectives[0].Criteria[0].Waiting, Is.EqualTo(new CriterionWaiting(true, "Merge pull request 42 now? [Merge it | Hold it for review]")));
        Assert.That(File().Objectives[0].Criteria[0].WaitsOnOwner, Is.True);

        Call("set_waiting", Args("work", "run the checks in QA"));
        Assert.That(File().Objectives[0].Criteria[0].Waiting, Is.EqualTo(new CriterionWaiting(false, "run the checks in QA")));
        Assert.That(System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md"), Does.Contain("- [ ] One.\n      Waiting: work: run the checks in QA\n- [ ] Two."));

        Call("set_waiting", Args("none", null));
        Assert.That(File().Objectives[0].Criteria[0].Waiting, Is.Null);
        Assert.That(File().Objectives[0].Criteria[0].Text, Is.EqualTo("One."));
    }

    private static JsonObject Ask(string who, string? question, params string[] options) => new()
    {
        ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "One.", ["who"] = who, ["question"] = question,
        ["options"] = new JsonArray([.. options.Select(option => (JsonNode)option)]),
    };

    [Test]
    public void SetWaiting_OnAPerson_WithoutAQuestionAndOptions_IsRefused_AndSaysWhatToGive()
    {
        ProjectToolOutcome topic = Call("set_waiting", new JsonObject
        {
            ["objective"] = "0.1", ["criterion"] = 1, ["text"] = "One.", ["who"] = "owner", ["what"] = "a night to run it",
        });

        Assert.That(topic.Text, Does.Contain("needs question").And.Contain("options"));
        Assert.That(Call("set_waiting", Ask("owner", "A night to run it", "Tonight")).Text, Does.Contain("needs question"), "not a question");
        Assert.That(Call("set_waiting", Ask("owner", "Which night?")).Text, Does.Contain("needs question"), "no options");
        Assert.That(Call("set_waiting", Ask("owner", "Which night?", "Tonight")).Text, Does.Contain("2 to 4 short answers"),
            "one option: the owner chooses from listed actions (Nigel, 2026-12-02)");
        Assert.That(Call("set_waiting", Ask("the gateway team", "Which night?", "A | B")).Text, Does.Contain("needs question"), "a bar in an option");
        Assert.That(File().Objectives[0].Criteria[0].Waiting, Is.Null, "nothing written");
    }

    [Test]
    public void SetWaiting_AQuestionTheOwnerHasAnswered_IsRefused_AndGivesHisAnswer()
    {
        string path = _folder.Home(Project) + "/project.md";
        System.IO.File.WriteAllText(path, ProjectFileEditor.AddDecision(System.IO.File.ReadAllText(path), new DateOnly(2026, 11, 28),
            "Answered: Which night can it run? → Tonight", "owner"));

        ProjectToolOutcome refused = Call("set_waiting", Ask("owner", "Which night can it run?", "Tonight", "Tomorrow"));

        Assert.That(refused.Text, Does.Contain("already answered").And.Contain(": Tonight."));
        Assert.That(File().Objectives[0].Criteria[0].Waiting, Is.Null);
    }

    [Test]
    public void SetWaiting_OnSomeoneByName_WritesTheOnForm_AndRefusesANameWithAColon()
    {
        JsonObject Args(string who) => Ask(who, "Do the EC answers stand?", "They stand", "They change");

        Call("set_waiting", Args("the gateway team"));
        Assert.That(System.IO.File.ReadAllText(_folder.Home(Project) + "/project.md"),
            Does.Contain("- [ ] One.\n      Waiting: on the gateway team: Do the EC answers stand? [They stand | They change]\n"));
        Assert.That(File().Objectives[0].Criteria[0].Waiting!.Asks.Single(),
            Is.EqualTo(new WaitingAsk(false, "Do the EC answers stand? [They stand | They change]") { On = "the gateway team" }));

        Call("set_waiting", Args("Owner: team"));
        Call("set_waiting", Args(new string('a', WaitingAsk.LongestWho + 1)));
        Assert.That(File().Objectives[0].Criteria[0].Waiting!.On, Is.EqualTo("the gateway team"), "both refused, so unchanged");
    }

    [Test]
    public void TheReader_KeepsWaitingAndEvidenceLinesOutOfTheCriterionsText()
    {
        ProjectFile file = ProjectFileReader.Read("x", TestProjectsFolder.ProjectText("X", body: "## Phase 0: S\n\n### Objective 0.1: O\n"
            + "- [ ] A long criterion\n      that wraps.\n      Waiting: owner: name the pilot users\n- [x] Done.\n      Evidence: review.md\n"
            + "- [ ] No note.\n\n**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n")).File!;
        IReadOnlyList<ProjectCriterion> criteria = file.Objectives[0].Criteria;

        Assert.That(criteria.Select(criterion => criterion.Text), Is.EqualTo(new[] { "A long criterion that wraps.", "Done.", "No note." }));
        Assert.That(criteria[0].Waiting, Is.EqualTo(new CriterionWaiting(true, "name the pilot users")));
        Assert.That(criteria[1].Evidence, Is.EqualTo("review.md"));
        Assert.That(criteria.Select(criterion => criterion.WaitsOnOwner), Is.EqualTo(new[] { true, false, false }), "no note waits on work (G37b)");
    }

    [Test]
    public void TheToolsAreOffered_AndOnlyTheOwnersActsAskInTheTab()
    {
        Assert.That(ProjectTools.Names, Is.SubsetOf(TheseusMcp.ToolNames));
        Assert.That(ProjectTools.Names.Where(TheseusMcp.PreApproved.Contains),
            Is.EqualTo(new[] { "now_at", "tick_criterion", "record_decision", "set_waiting" }), "decision G9");
        Assert.That(McpHandler.Instructions, Does.Contain("now_at(stage, doing)"));
    }
}
