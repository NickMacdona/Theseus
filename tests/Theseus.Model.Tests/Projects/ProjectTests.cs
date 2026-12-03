using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Projects;

/// <summary>A project answers who belongs, which pieces are open, which gates have passed and which cards clash.</summary>
[TestFixture]
public class ProjectTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private ProjectSet ReadAll(ProjectBoardFacts board)
    {
        IReadOnlyList<ProjectFileReading> readings = new ProjectFileRepository().ReadAll(_folder.Folder);

        return new ProjectSet(readings, ProjectMembers.From(readings), board);
    }

    private static ProjectBoardFacts Board(IReadOnlyList<PieceCard> cards, IReadOnlyList<Link>? links = null,
        IReadOnlyList<SpecAcceptance>? acceptances = null) =>
        new(acceptances ?? [], [], cards, links ?? [], StageReports.None);

    private void WriteAlpha(string card) =>
        _folder.Write("alpha/project.md", TestProjectsFolder.ProjectText("Alpha", body: "## Phase 0: Start\n\n### Objective 0.1: X\n"
            + "- [ ] A.\n\n**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n"
            + $"| {card} | alpha-piece | owner/x | a-repo |\n"));

    [Test]
    public void ACardItsTableNames_BelongsToIt_AndOneNoTableNames_DoesNot()
    {
        WriteOne(_folder, "feature");

        Project one = ReadAll(Board([Card(ACard), Card("stranger")])).Named(OneProject)!;

        Assert.That(one.Owns(ACard), Is.True);
        Assert.That(one.Owns("stranger"), Is.False);
    }

    [Test]
    public void AVerifierNoTableNames_BelongsWhereTheCardItReportsBackToIs()
    {
        WriteOne(_folder, "feature");
        PieceCard verifier = Card("checker") with { Role = WorkstreamRole.Verifier };

        Project one = ReadAll(Board([Card(ACard), verifier], [NewLink(LinkKind.ReportsBack, "checker", ACard)])).Named(OneProject)!;

        Assert.That(one.Owns("checker"), Is.True);
        Assert.That(one.Others.Select(card => card.Key), Is.EqualTo(new[] { "checker" }), "it works no piece of its own");
    }

    [Test]
    public void APieceWhoseSpecWaits_IsOpen_AndItsGateHasNotPassed()
    {
        WriteOne(_folder, "feature", Files("spec.md"));

        Project one = ReadAll(Board([Card(ACard)])).Named(OneProject)!;

        Assert.That(one.OpenPieces.Select(piece => piece.Name), Is.EqualTo(new[] { APiece }));
        Assert.That(one.PassedGates, Is.Empty);
        Assert.That(one.GateOf(APiece).Status, Is.EqualTo(GateState.Waiting));
    }

    [Test]
    public void ASpecAcceptedAtTheVersionOnDisk_HasPassedItsGate_AndCounts()
    {
        ProjectFileReading reading = WriteOne(_folder, "feature", Files("spec.md"));
        SpecAcceptance accepted = new SpecAcceptance(OneProject, APiece, reading.Artefacts[APiece].SpecHash!, DateTimeOffset.UnixEpoch);

        Project one = ReadAll(Board([Card(ACard)], acceptances: [accepted])).Named(OneProject)!;

        Assert.That(one.PassedGates, Is.EqualTo(new[] { APiece }));
        Assert.That(one.AcceptedSpecs, Is.EqualTo(1));
    }

    [Test]
    public void APieceWhoseObjectiveIsDone_IsNotOpen()
    {
        WriteOne(_folder, "freeform", Files("plan.md"), objectiveDone: true);

        Assert.That(ReadAll(Board([Card(ACard)])).Named(OneProject)!.OpenPieces, Is.Empty);
    }

    [Test]
    public void ACardTwoProjectsName_IsAClashOfBoth_ShownInTheFirstByName()
    {
        WriteOne(_folder, "feature");
        WriteAlpha(ACard);

        ProjectSet projects = ReadAll(Board([Card(ACard)]));

        Assert.That(projects.Clashes, Is.EqualTo(new[] { new ProjectClash(ACard, ["alpha", OneProject]) }).Using(new ClashComparer()));
        Assert.That(projects.Named("alpha")!.Clashes.Single().ShownIn, Is.EqualTo("alpha"));
        Assert.That(projects.Named(OneProject)!.Clashes.Single().CardKey, Is.EqualTo(ACard));
        Assert.That(projects.Named("alpha")!.WorkedPieces.Select(piece => piece.CardKey), Is.EqualTo(new[] { ACard }));
        Assert.That(projects.Named(OneProject)!.WorkedPieces, Is.Empty, "a card is worked in one project only");
    }

    [Test]
    public void KeepingAClashingCardInOneProject_TakesItOutOfEveryOther_AndANameNotInTheClash_TakesNothing()
    {
        ProjectClash clash = new ProjectClash(ACard, ["alpha", "beta", "gamma"]);

        Assert.That(clash.LeftBy("BETA"), Is.EqualTo(new[] { "alpha", "gamma" }));
        Assert.That(clash.LeftBy("delta"), Is.Empty);
    }

    [Test]
    public void AClash_IsAWaitInEachProject_ThatNamesTheCard_WithBothProjectsAsItsAnswers()
    {
        WriteOne(_folder, "feature");
        WriteAlpha(ACard);
        ProjectSet projects = ReadAll(Board([Card(ACard)]));
        ProjectOverviewFacts facts = new ProjectOverviewFacts([], [], key => $"title of {key}");

        foreach (string name in new[] { "alpha", OneProject })
        {
            WaitItem wait = projects.Named(name)!.Overview(facts).Waits.Single(each => each.Kind == WaitKind.KeepInOneProject);

            Assert.That(wait.CardKey, Is.EqualTo(ACard));
            Assert.That(wait.Options, Is.EqualTo(new[] { "alpha", OneProject }));
            Assert.That(wait.Button, Is.EqualTo("Keep it in alpha"));
        }
    }

    [Test]
    public void AProjectThatDoesNotRead_IsNotAsked()
    {
        _folder.Write("pinned/project.md", TestProjectsFolder.ProjectText("Pinned", kit: "method-v0.1"));

        Assert.That(ReadAll(ProjectBoardFacts.Empty).Named("pinned"), Is.Null);
    }

    private sealed class ClashComparer : IEqualityComparer<ProjectClash>
    {
        public bool Equals(ProjectClash? x, ProjectClash? y) =>
            x is not null && y is not null && x.CardKey == y.CardKey && x.Projects.SequenceEqual(y.Projects);

        public int GetHashCode(ProjectClash obj) => obj.CardKey.GetHashCode(StringComparison.Ordinal);
    }
}
