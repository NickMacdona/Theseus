using Theseus.Model.Domain;
using Theseus.Model.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Projects;

/// <summary>
/// A piece under an objective that is Done with its criteria met counts as done, whatever its old records lack, unless
/// its session is still at it.
/// </summary>
[TestFixture]
public class SettledPieceTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void AFeaturePieceWithNoRecords_UnderADoneObjective_IsDone()
    {
        PieceStatus status = OnePiece(_folder, "feature", objectiveDone: true).Status;

        Assert.That(status.State, Is.EqualTo(StageNodeState.Done));
        Assert.That(status.Text, Is.EqualTo("Done: objective 0.1 is done."));
    }

    [Test]
    public void AFeaturePieceWithNoRecords_UnderAnOpenObjective_IsStillToDo()
    {
        Assert.That(OnePiece(_folder, "feature").Status.State, Is.EqualTo(StageNodeState.ToDo));
    }

    [Test]
    public void APieceWhoseOldEvidenceIsOpen_UnderADoneObjective_IsDone_NotBeingChecked()
    {
        Dictionary<string, string> records = Files("spec.md");
        records["evidence.md"] = "Prose with no result block.\n";

        PieceStatus status = OnePiece(_folder, "feature", records, accepted: true, objectiveDone: true).Status;

        Assert.That(status.State, Is.EqualTo(StageNodeState.Done));
    }

    [Test]
    public void AWorkingPiece_UnderADoneObjective_StaysBusy()
    {
        PieceStatus status = OnePiece(_folder, "feature", card: Card(ACard, SessionLifecycle.Running), objectiveDone: true).Status;

        Assert.That(status.State, Is.EqualTo(StageNodeState.Busy));
    }

    [Test]
    public void AnAskingPiece_UnderADoneObjective_StillWaitsForYou()
    {
        PieceStatus status = OnePiece(_folder, "feature", card: Card(ACard, SessionLifecycle.NeedsAttention), objectiveDone: true).Status;

        Assert.That(status.State, Is.EqualTo(StageNodeState.WaitingOnYou));
    }

    [Test]
    public void AnObjectiveMarkedNext_WithEveryCriterionTicked_DoesNotSettleItsPieces()
    {
        WriteOne(_folder, "feature", objectiveDone: true);
        string text = File.ReadAllText(Path.Combine(_folder.Folder, OneProject, "project.md"))
            .Replace("### Objective 0.1: Something", "### Objective 0.1: Something (Next)", StringComparison.Ordinal);
        _folder.Write($"{OneProject}/project.md", text);
        ProjectFileReading reading = Read(_folder, OneProject);

        PieceOfWork piece = PiecesOfWork.Build(reading, _ => null, [Card(ACard)], []).Single();

        Assert.That(piece.IsObjectiveDone, Is.False);
        Assert.That(piece.Status.State, Is.EqualTo(StageNodeState.ToDo));
    }
}
