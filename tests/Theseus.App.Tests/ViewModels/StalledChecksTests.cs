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
    private RecordingLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _records = Directory.CreateTempSubdirectory("theseus-stalled-checks-").FullName;
        _fixture = new BoardFixture().With("builder");
        _fixture.Board.Refresh();
        _book = new StepCheckRecordBook();
        _asked = [];
        _refreshes = 0;
        _log = new RecordingLog();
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

    [Test]
    public void StartAgain_OnAHeldCard_StartsNothing_SaysWhyInTheLog_AndReadsTheBoardAgain()
    {
        Stalled(Held).StartAgain("builder");

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Is.Empty);
            Assert.That(_log.Said, Has.Some.EqualTo($"the owner's Start again did not start it: {Held}"));
            Assert.That(_refreshes, Is.EqualTo(1));
        });
    }

    [Test]
    public void AHeldStepsBox_ShowsStartAgainOff_WithTheReasonBesideIt()
    {
        PieceActionViewModel startAgain = Stalled(Held).ActionsFor(Piece(_book.Of(_records).Read()))[0];

        Assert.Multiple(() =>
        {
            Assert.That(startAgain.Label, Is.EqualTo("Start review and tests again"));
            Assert.That(startAgain.IsEnabled, Is.False);
            Assert.That(startAgain.Note, Is.EqualTo(Held));
            Assert.That(startAgain.ToolTip, Is.EqualTo(Held));
        });
    }

    [Test]
    public void AStepTheOwnerHolds_KeepsClearThePass_WithStartAgainOff()
    {
        PieceOfWork held = Piece(_book.Of(_records).Read()) with
        {
            Card = new PieceCard("builder", "Login", "#208DD7", Theseus.Model.Domain.SessionLifecycle.NotStarted) { ChecksHeld = Held },
        };

        IReadOnlyList<PieceActionViewModel> actions = Stalled(Held).ActionsFor(held);

        Assert.Multiple(() =>
        {
            Assert.That(held.ChecksStalledBecause, Is.Null);
            Assert.That(actions.Select(action => (action.Label, action.IsEnabled)).Take(2),
                Is.EqualTo(new[] { ("Start review and tests again", false), ("Clear the pass", true) }));
        });
    }

    [Test]
    public void TheHold_IsWhatTheCardsHoldSays() =>
        Assert.That(Stalled(Held).HoldOf("builder"), Is.EqualTo(Held));

    [Test]
    public void AConfirmedStepsLeftoverPass_OffersNoneOfThem() =>
        Assert.That(Stalled().ActionsFor(Piece(_book.Of(_records).Read()) with { IsReportConfirmed = true }), Is.Empty);

    private const string Held = "Bug fixing is stopped: let it run by starting it, then Start again.";

    private StalledChecks Stalled(string? hold = null) =>
        new(_asked.Add, _ => hold, key => new CheckStepFacts(key, "Login", "login", _records, "main", string.Empty, DateTimeOffset.UnixEpoch), _book,
            _fixture.Board.Card, _log, () => _refreshes++);

    private static PieceOfWork Piece(CheckHistory checks) =>
        new PieceOfWork("login", "builder", "Login", "1.1", "Sign in", PipelineKind.Feature, null, false, []) { IsCurrentPiece = true, Checks = checks };

    private sealed class RecordingLog : ICheckLog
    {
        public List<string> Said { get; } = [];

        public void Did(string builder, string what) => Said.Add(what);

        public void Failed(string builder, Exception exception)
        {
        }
    }
}
