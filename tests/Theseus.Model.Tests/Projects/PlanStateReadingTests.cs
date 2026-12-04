using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// The state of each phase and objective is the word project.md writes at the end of its heading; phases may be numbered
/// from 1, so the plan's reading notes are a section of their own rather than an empty phase 0.
/// </summary>
[TestFixture]
public class PlanStateReadingTests
{
    private const string Table = "**Pipeline:** freeform\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n";

    private static ProjectFile Read(string body) =>
        ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: body)).File
        ?? throw new AssertionException(ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: body)).Reason ?? "unreadable");

    [Test]
    public void AHeadingsStateWord_IsReadAsItsState_AndLeftOutOfItsName()
    {
        ProjectFile file = Read("## Phase 1: Foundations (Done)\n\n### Objective 1.1: The kit (Under way)\n- [ ] One.\n\n" + Table);

        Assert.That((file.Phases[0].Name, file.Phases[0].State), Is.EqualTo(("Foundations", PlanState.Done)));
        Assert.That((file.Objectives[0].Title, file.Objectives[0].State), Is.EqualTo(("The kit", PlanState.UnderWay)));
    }

    [Test]
    public void ANoteAfterTheStateWord_StaysInTheName()
    {
        ProjectFile file = Read("## Phase 1: Away from the desk (Later, optional)\n");

        Assert.That((file.Phases[0].Name, file.Phases[0].State), Is.EqualTo(("Away from the desk (optional)", PlanState.Later)));
    }

    [Test]
    public void BracketsThatAreNotAState_StayInTheTitle_AndGiveNoState()
    {
        ProjectFile file = Read("## Phase 1: Start\n\n### Objective 1.1: Read it (all of it)\n- [ ] One.\n\n" + Table);

        Assert.That((file.Objectives[0].Title, file.Objectives[0].State), Is.EqualTo(("Read it (all of it)", (PlanState?)null)));
    }

    [Test]
    public void PhasesNumberedFromOne_Read_WithTheReadingNotesAsASectionOfTheirOwn()
    {
        ProjectFile file = Read("## How to read this plan\n\nTop to bottom.\n\n## Phase 1: First (Under way)\n\n## Phase 2: Second (Later)\n");

        Assert.That(file.Phases.Select(phase => phase.Number), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public void APhaseThatSkipsANumber_IsStillRefused()
    {
        ProjectFileReading reading = ProjectFileReader.Read("p", TestProjectsFolder.ProjectText("P", body: "## Phase 1: First\n\n## Phase 3: Third\n"));

        Assert.That(reading.Reason, Does.Contain("phase 3 is out of order"));
    }

    [Test]
    public void APhaseMarkedDone_IsDone_WhateverItsTicks()
    {
        ProjectFile file = Read("## Phase 1: First (Done)\n\n### Objective 1.1: O (Done)\n- [ ] One.\n\n" + Table);

        Assert.That((file.Phases[0].IsMarkedDone, file.Objectives[0].IsMarkedDone, file.Objectives[0].IsDone), Is.EqualTo((true, true, false)));
    }
}
