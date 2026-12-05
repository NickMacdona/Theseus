using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>A ticked criterion whose evidence names a piece's report records that report as accepted.</summary>
[TestFixture]
public class AcceptanceEvidenceTests
{
    private static ProjectObjective With(bool ticked, string evidence) =>
        new("2.7", "A worktree per repo", [new ProjectCriterion("One.", ticked, 10) { Evidence = evidence }], [], [], 9);

    [Test]
    public void ATickedCriterion_NamingTheSlugAndItsReport_RecordsItAccepted()
    {
        Assert.That(new AcceptanceEvidence(With(true, "worktree-per-repo REPORT.md, accepted 2026-11-25")).Names("worktree-per-repo"), Is.True);
    }

    [Test]
    public void AnUntickedCriterion_RecordsNothing()
    {
        Assert.That(new AcceptanceEvidence(With(false, "worktree-per-repo REPORT.md, accepted 2026-11-25")).Names("worktree-per-repo"), Is.False);
    }

    [Test]
    public void EvidenceThatNamesNoReport_RecordsNothing()
    {
        Assert.That(new AcceptanceEvidence(With(true, "work/worktree-per-repo, merged a33a26b")).Names("worktree-per-repo"), Is.False);
    }

    [Test]
    public void ASlugInsideALongerSlug_IsNotNamed()
    {
        Assert.That(new AcceptanceEvidence(With(true, "worktree-per-repo-2 REPORT.md, accepted 2026-11-25")).Names("worktree-per-repo"), Is.False);
    }
}
