using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.ViewModels;

/// <summary>A step whose pass of review and tests is stalled is started again or cleared from the board, and can be checked independently meanwhile.</summary>
[TestFixture]
public class StalledChecksTests
{
    private string _records = string.Empty;
    private BoardFixture _fixture = null!;
    private StepCheckRecordBook _book = null!;
    private List<string> _asked = null!;
    private int _refreshes;

    [SetUp]
    public void SetUp()
    {
        _records = Directory.CreateTempSubdirectory("theseus-stalled-checks-").FullName;
        _fixture = new BoardFixture().With("builder");
        _fixture.Board.Refresh();
        _book = new StepCheckRecordBook();
        _asked = [];
        _refreshes = 0;
        _book.Of(_records).Begin();
        _book.Of(_records).Stall("its review card could not be started");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_records, recursive: true);

    [Test]
    public void ClearThePass_LeavesNoPassUnderWay_AndReadsTheBoardAgain()
    {
        Stalled().Clear("builder");

        Assert.Multiple(() =>
        {
            Assert.That(_book.Of(_records).Read().IsUnderway, Is.False);
            Assert.That(_refreshes, Is.EqualTo(1));
        });
    }

    [Test]
    public void StartAgain_AsksForThePassAgain()
    {
        Stalled().StartAgain("builder");

        Assert.That(_asked, Is.EqualTo(new[] { "builder" }));
    }

    [Test]
    public void AStalledStepsBox_OffersStartAgain_ClearThePass_AndIndependentCheck()
    {
        _fixture.Card("builder")!.VerifyWithHoldoutsCommand = new Command(_ => { }, _ => true);

        IReadOnlyList<PieceActionViewModel> actions = Stalled().ActionsFor(Piece(_book.Of(_records).Read()));

        Assert.Multiple(() =>
        {
            Assert.That(actions.Select(action => action.Label), Is.EqualTo(new[] { "Start review and tests again", "Clear the pass", "Independent check…" }));
            Assert.That(actions.All(action => action.IsEnabled), Is.True);
        });
    }

    [Test]
    public void AStepWhosePassRuns_OffersNoneOfThem()
    {
        _book.Of(_records).Clear();

        Assert.That(Stalled().ActionsFor(Piece(_book.Of(_records).Read())), Is.Empty);
    }

    private StalledChecks Stalled() =>
        new(_asked.Add, key => new CheckStepFacts(key, "Login", "login", _records, "main", string.Empty, DateTimeOffset.UnixEpoch), _book,
            _fixture.Board.Card, new SilentLog(), () => _refreshes++);

    private static PieceOfWork Piece(CheckHistory checks) =>
        new PieceOfWork("login", "builder", "Login", "1.1", "Sign in", PipelineKind.Feature, null, false, []) { IsCurrentPiece = true, Checks = checks };

    private sealed class SilentLog : ICheckLog
    {
        public void Did(string builder, string what)
        {
        }

        public void Failed(string builder, Exception exception)
        {
        }
    }
}
