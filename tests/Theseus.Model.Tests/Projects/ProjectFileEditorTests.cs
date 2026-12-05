using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// The owner's edits to a project file are each the smallest change: the line they add, remove or change, and every
/// other byte as it was, line endings included (1.1c AC 9). An edit that cannot be made is refused with its reason.
/// </summary>
[TestFixture]
public class ProjectFileEditorTests
{
    private const string File =
        "# A project\n\n**Kit:** method-v0.2\n**Primary branch:** owner/project\n\n" +
        "Prose a session wrote, left alone.\n\n" +
        "## Phase 0: Start\n\n**Exit gate:** the owner says so.\n\n" +
        "### Objective 0.1: First\n\n- [ ] One.\n- [x] Two.\n\n**Pipeline:** feature\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| git-22 | first-slug | owner/first-slug | repo |\n\n" +
        "### Objective 0.2: Second\n\n- [ ] Three.\n\n**Pipeline:** [to be chosen]\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n\n" +
        "## Phase 1: Next\n\n### Objective 1.1: Later\n\n- [ ] Four.\n\n**Pipeline:** feature\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n\n" +
        "## Decisions\n\n| Date | Decision | By |\n|---|---|---|\n";

    private static readonly ProjectWorkstreamRow NewRow = new("other-card", "new-slug", "owner/new-slug", "repo", 0);

    private static ProjectFile Read(string text) =>
        ProjectFileReader.Read("a-project", text).File ?? throw new AssertionException("the edit left the file unreadable");

    // The edited text with one line taken out is the original, so nothing else moved.
    private static void AssertOnlyAdded(string before, string after, string line)
    {
        List<string> lines = after.Split('\n').ToList();
        Assert.That(lines.Remove(line), Is.True, $"'{line}' is not in the edited file");
        Assert.That(string.Join('\n', lines), Is.EqualTo(before));
    }

    [Test]
    public void AddingARow_PutsItAtTheEndOfTheObjectivesTable_AndChangesNothingElse()
    {
        string edited = ProjectFileEditor.AddRow(File, "0.1", NewRow);

        AssertOnlyAdded(File, edited, "| other-card | new-slug | owner/new-slug | repo |");
        Assert.That(Read(edited).ObjectiveOf("new-slug")!.Number, Is.EqualTo("0.1"));
    }

    [Test]
    public void AddingARow_ToAnEmptyTable_PutsItUnderTheSeparator()
    {
        string edited = ProjectFileEditor.AddRow(File, "0.2", NewRow);

        AssertOnlyAdded(File, edited, "| other-card | new-slug | owner/new-slug | repo |");
        Assert.That(Read(edited).ObjectiveOf("new-slug")!.Number, Is.EqualTo("0.2"));
    }

    [Test]
    public void RemovingACard_TakesOutItsRows_AndNothingElse()
    {
        string added = ProjectFileEditor.AddRow(File, "0.1", NewRow);

        Assert.That(ProjectFileEditor.RemoveRows(added, "other-card"), Is.EqualTo(File));
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.RemoveRows(File, "not-named"));
    }

    [Test]
    public void TickingACriterion_ChangesOnlyItsBox()
    {
        ProjectCriterion one = Read(File).Objectives[0].Criteria[0];

        string ticked = ProjectFileEditor.SetCriterion(File, one.Line, ticked: true);

        Assert.That(ticked, Is.EqualTo(File.Replace("- [ ] One.", "- [x] One.", StringComparison.Ordinal)));
        Assert.That(ProjectFileEditor.SetCriterion(ticked, one.Line, ticked: false), Is.EqualTo(File));
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriterion(File, 1, ticked: true), "the title is not a criterion");
    }

    [Test]
    public void RenamingAnObjective_KeepsItsNumber()
    {
        string renamed = ProjectFileEditor.RenameObjective(File, "0.2", "Second, renamed");

        Assert.That(renamed, Is.EqualTo(File.Replace("### Objective 0.2: Second\n", "### Objective 0.2: Second, renamed\n", StringComparison.Ordinal)));
    }

    [Test]
    public void AddingAnObjective_NumbersItAfterThePhasesLast_AtThePhasesEnd()
    {
        (string? edited, string? number, _) = ProjectFileEditor.AddObjective(File, 0, "Third", ["Five.", " "]);
        ProjectFile file = Read(edited);

        Assert.That(number, Is.EqualTo("0.3"));
        Assert.That(file.Phases[0].Objectives.Select(objective => objective.Number), Is.EqualTo(new[] { "0.1", "0.2", "0.3" }));
        Assert.That(file.Phases[0].Objectives[2].Criteria.Single().Text, Is.EqualTo("Five."));
        Assert.That(file.Phases[1].Objectives.Single().Number, Is.EqualTo("1.1"), "the next phase is untouched");
        Assert.That(edited, Does.StartWith(File[..File.IndexOf("## Phase 1", StringComparison.Ordinal)].TrimEnd('\n')));
    }

    [Test]
    public void WindowsLineEndings_AreKept()
    {
        string crlf = File.Replace("\n", "\r\n", StringComparison.Ordinal);

        string edited = ProjectFileEditor.AddRow(crlf, "0.1", NewRow);

        Assert.That(edited.Replace("\r\n", "\n", StringComparison.Ordinal), Is.EqualTo(ProjectFileEditor.AddRow(File, "0.1", NewRow)));
        Assert.That(edited.Split("\r\n").Length, Is.EqualTo(edited.Split('\n').Length), "no bare line feed was added");
    }

    [Test]
    public void AnEditToAnObjectiveThatIsNotThere_OrAFileThatDoesNotRead_IsRefused()
    {
        Assert.That(Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.AddRow(File, "9.9", NewRow))!.Message,
            Is.EqualTo("there is no objective 9.9"));
        Assert.That(Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.AddRow("no title", "0.1", NewRow))!.Message,
            Does.StartWith("the file does not read"));
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.RenameObjective(File, "0.1", "two\nlines"));
    }

    [Test]
    public void ARowWithASlugTheFileHasAlready_IsRefused_RatherThanBreakingTheFile()
    {
        ProjectWorkstreamRow taken = NewRow with { Slug = "first-slug" };

        Assert.That(Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.AddRow(File, "0.2", taken))!.Message,
            Is.EqualTo("the slug first-slug is already in project's table, for git-22"));
    }

    [Test]
    public void InAFileWithMixedLineEndings_EditsLandOnTheLineTheReaderCounted_AndEachLineKeepsItsEnding()
    {
        // As a CRLF file looks after a session wrote one line with a bare line feed.
        string mixed = File.Replace("\n", "\r\n", StringComparison.Ordinal)
            .Replace("- [ ] One.\r\n", "- [ ] One.\n", StringComparison.Ordinal);
        ProjectCriterion two = Read(mixed).Objectives[0].Criteria[1];

        string ticked = ProjectFileEditor.SetCriterion(mixed, two.Line, ticked: false);

        Assert.That(ticked, Is.EqualTo(mixed.Replace("- [x] Two.", "- [ ] Two.", StringComparison.Ordinal)));

        string removed = ProjectFileEditor.RemoveRows(ProjectFileEditor.AddRow(mixed, "0.1", NewRow), "other-card");

        Assert.That(removed, Is.EqualTo(mixed));
    }

    [Test]
    public void ATableHeaderWrittenWithOtherSpacing_IsStillFound()
    {
        string spaced = File.Replace("| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n| git-22",
            "|Workstream|Slug|Branch|Repos|\n|---|---|---|---|\n| git-22", StringComparison.Ordinal);
        Assume.That(Read(spaced).ObjectiveOf("first-slug"), Is.Not.Null, "the reader accepts it");

        Assert.That(Read(ProjectFileEditor.AddRow(spaced, "0.1", NewRow)).ObjectiveOf("new-slug")!.Number, Is.EqualTo("0.1"));
    }

    [Test]
    public void AnObjectiveAddedToTheLastPhase_OfAFileWithNoFinalLineEnding_Reads()
    {
        string noEnding = File[..File.IndexOf("## Decisions", StringComparison.Ordinal)].TrimEnd('\n');

        (string? edited, string? number, _) = ProjectFileEditor.AddObjective(noEnding, 1, "Last", ["Six."]);

        Assert.That((number, Read(edited).Phases[1].Objectives.Count), Is.EqualTo(("1.2", 2)));
        Assert.That(edited, Does.StartWith(noEnding + "\n"));
    }

    private const string Unwritten =
        "# A project\n\n**Kit:** method-v0.2\n**Primary branch:** owner/project\n\n" +
        "## Phase 0: Unattended\n\n" +
        "### Objective 0.1: Placeholder alone\n[criteria to be written]\n\n**Pipeline:** feature\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n" +
        "### Objective 0.2: Placeholder after prose\nWhy it matters, in prose. [criteria to be written]\n\n**Pipeline:** feature\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n" +
        "### Objective 0.3: No placeholder\n**Round:** 1\n\n**Pipeline:** feature\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n" +
        "### Objective 0.4: Some met already\n\n- [x] Met.\n      Waiting: work: W1\n      Evidence: commit abc\n- [ ] Open.\n" +
        "      Waiting: owner: a night to run it\n\n**Pipeline:** feature\n" +
        "| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n";

    [Test]
    public void SettingCriteria_ReplacesAPlaceholderOnItsOwnLine_AndNothingElse()
    {
        (string edited, int first) = ProjectFileEditor.SetCriteria(Unwritten, "0.1", ["A card runs headless.", " Its cost is recorded. "]);

        Assert.That(first, Is.EqualTo(0));
        Assert.That(edited, Is.EqualTo(Unwritten.Replace("0.1: Placeholder alone\n[criteria to be written]\n",
            "0.1: Placeholder alone\n- [ ] A card runs headless.\n- [ ] Its cost is recorded.\n", StringComparison.Ordinal)));
        Assert.That(Read(edited).Objectives[0].Criteria.Select(criterion => criterion.Text),
            Is.EqualTo(new[] { "A card runs headless.", "Its cost is recorded." }));
    }

    [Test]
    public void SettingCriteria_TakesAPlaceholderOffTheEndOfProse_AndKeepsTheProse()
    {
        string edited = ProjectFileEditor.SetCriteria(Unwritten, "0.2", ["One."]).Text;

        Assert.That(edited, Is.EqualTo(Unwritten.Replace("Why it matters, in prose. [criteria to be written]\n",
            "Why it matters, in prose.\n- [ ] One.\n", StringComparison.Ordinal)));
    }

    [Test]
    public void SettingCriteria_WithNoPlaceholder_GoesBeforeThePipelineLine_AndTheRoundLineStaysUnderTheHeading()
    {
        string edited = ProjectFileEditor.SetCriteria(Unwritten, "0.3", ["One."]).Text;

        Assert.That(edited, Is.EqualTo(Unwritten.Replace("**Round:** 1\n\n**Pipeline:**", "**Round:** 1\n- [ ] One.\n\n**Pipeline:**",
            StringComparison.Ordinal)));
        Assert.That(Read(edited).Objectives[2].Round, Is.EqualTo(1));
    }

    [Test]
    public void SettingCriteria_OnAnObjectiveThatHasSome_AppendsThem_AndKeepsEveryTickEvidenceAndWaitingLine()
    {
        (string edited, int first) = ProjectFileEditor.SetCriteria(Unwritten, "0.4", ["Later.", "Last."]);
        IReadOnlyList<ProjectCriterion> criteria = Read(edited).Objectives[3].Criteria;

        Assert.That(first, Is.EqualTo(2));
        Assert.That(edited, Is.EqualTo(Unwritten.Replace("      Waiting: owner: a night to run it\n",
            "      Waiting: owner: a night to run it\n- [ ] Later.\n- [ ] Last.\n", StringComparison.Ordinal)));
        Assert.That(criteria.Select(criterion => (criterion.Text, criterion.IsTicked, criterion.Evidence)), Is.EqualTo(new[]
        {
            ("Met.", true, "commit abc"), ("Open.", false, (string?)null), ("Later.", false, null), ("Last.", false, null),
        }));
        Assert.That(criteria[1].Waiting, Is.EqualTo(new CriterionWaiting(true, "a night to run it")));
    }

    [Test]
    public void SettingCriteria_RefusesACriterionTheObjectiveHasAlready_OrOneGivenTwice()
    {
        Assert.That(Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(Unwritten, "0.4", ["New.", "Met."]))!.Message,
            Is.EqualTo("objective 0.4 would have the criterion \"Met.\" twice"));
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(Unwritten, "0.1", ["A.", "A."]));

        string once = ProjectFileEditor.SetCriteria(Unwritten, "0.1", ["A."]).Text;

        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(once, "0.1", ["A."]), "a retried call");
    }

    [Test]
    public void SettingCriteria_IsRefused_ForNoCriteria_AnEmptyOrTwoLineOne_OrAnObjectiveThatIsNotThere()
    {
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(Unwritten, "0.1", []));
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(Unwritten, "0.1", [" "]));
        Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(Unwritten, "0.1", ["two\nlines"]));
        Assert.That(Assert.Throws<ProjectEditRefusedException>(() => ProjectFileEditor.SetCriteria(Unwritten, "9.9", ["A."]))!.Message,
            Is.EqualTo("there is no objective 9.9"));
    }

    [TestCase("0.1")]
    [TestCase("0.2")]
    [TestCase("0.3")]
    [TestCase("0.4")]
    public void SettingCriteria_InAWindowsFile_KeepsItsLineEndings(string objective)
    {
        string crlf = Unwritten.Replace("\n", "\r\n", StringComparison.Ordinal);

        string edited = ProjectFileEditor.SetCriteria(crlf, objective, ["One."]).Text;

        Assert.That(edited.Replace("\r\n", "\n", StringComparison.Ordinal), Is.EqualTo(ProjectFileEditor.SetCriteria(Unwritten, objective, ["One."]).Text));
        Assert.That(edited.Split("\r\n").Length, Is.EqualTo(edited.Split('\n').Length), "no bare line feed was added");
    }
}
