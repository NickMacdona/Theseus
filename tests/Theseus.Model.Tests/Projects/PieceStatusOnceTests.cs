using Theseus.Model.Domain;
using Theseus.Model.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Projects;

/// <summary>A piece's status is worked out once per piece; a copy works out its own, and equality ignores the keeping.</summary>
[TestFixture]
public class PieceStatusOnceTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private PieceOfWork Piece(string name) => TheseusPieces(_folder).Single(piece => piece.Name == name);

    [Test]
    public void ReadingTheStatusAgain_GivesTheSameStatus_WithoutWorkingItOutAgain()
    {
        PieceOfWork piece = Piece("project-view");
        PieceStatus first = piece.Status;

        Assert.That(piece.Status, Is.SameAs(first));
    }

    [Test]
    public void ACopyWithADifferentFact_WorksOutItsOwnStatus()
    {
        PieceOfWork piece = Piece("readme-runtime");
        PieceStatus before = piece.Status;

        PieceOfWork asking = piece with { IsCurrentPiece = true, Card = piece.Card! with { Lifecycle = SessionLifecycle.NeedsAttention } };

        Assert.Multiple(() =>
        {
            Assert.That((before.State, asking.Status.State), Is.EqualTo((StageNodeState.ToDo, StageNodeState.WaitingOnYou)));
            Assert.That(piece.Status, Is.EqualTo(before), "the original keeps its own");
        });
    }

    [Test]
    public void APieceWhoseStatusWasRead_EqualsOneWhoseWasNot()
    {
        IReadOnlyList<StageNode> stages = Piece("project-view").Stages;
        PieceOfWork read = new PieceOfWork("a-piece", "a-card", "A card", "1.1", "An objective", PipelineKind.Feature, null, false, stages);
        PieceOfWork unread = new PieceOfWork("a-piece", "a-card", "A card", "1.1", "An objective", PipelineKind.Feature, null, false, stages);
        _ = read.Status;

        Assert.That(read, Is.EqualTo(unread));
    }
}
