using Theseus.App.ViewModels;
using Theseus.Model.Diagnostics;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The refresh as a list of named steps: run in order, each timed as before, a projection-only rebuild that runs only
/// the projection steps, and a pass asked for during a pass merged into one more rather than nested.
/// </summary>
[TestFixture]
public sealed class ReconciliationTests
{
    private readonly List<string> _ran = [];
    private RecordingLog _log = new();

    [SetUp]
    public void SetUp()
    {
        _ran.Clear();
        _log = new RecordingLog();
    }

    [Test]
    public void Run_RunsEveryDueStepInOrder_AndTimesEachUnderARefreshPass()
    {
        Reconciliation reconcile = Of(Step("read"), Step("draw", projection: true), Step("skipped", isDue: () => false), Step("write"));

        reconcile.Run();

        Assert.Multiple(() =>
        {
            Assert.That(_ran, Is.EqualTo(new[] { "read", "draw", "write" }));
            Assert.That(_log.Passes, Is.EqualTo(new[] { "Refresh: read, draw, write" }));
        });
    }

    [Test]
    public void Rebuild_RunsTheProjectionStepsAlone_UnderARebuildPass()
    {
        Reconciliation reconcile = Of(Step("read"), Step("draw", projection: true), Step("write"), Step("redraw", projection: true));

        reconcile.Rebuild();

        Assert.Multiple(() =>
        {
            Assert.That(_ran, Is.EqualTo(new[] { "draw", "redraw" }));
            Assert.That(_log.Passes, Is.EqualTo(new[] { "Rebuild: draw, redraw" }));
        });
    }

    [Test]
    public void APassAskedForDuringAPass_RunsOnceAfterIt_NeverInsideIt()
    {
        Reconciliation? reconcile = null;
        int asked = 0;
        reconcile = Of(Step("read"), new ReconcileStep("asks", "Test", () =>
        {
            _ran.Add("asks");

            if (asked++ == 0)
            {
                reconcile!.Run();
                reconcile.Run();
                reconcile.Rebuild();
            }
        }), Step("write"));

        reconcile.Run();

        Assert.That(_ran, Is.EqualTo(new[] { "read", "asks", "write", "read", "asks", "write" }),
            "three asks during the first pass make one full pass after it");
    }

    [Test]
    public void RebuildsAskedForDuringAPass_MergeIntoOneRebuild()
    {
        Reconciliation? reconcile = null;
        int asked = 0;
        reconcile = Of(Step("read"), new ReconcileStep("draw", "Test", () =>
        {
            _ran.Add("draw");

            if (asked++ == 0)
            {
                reconcile!.Rebuild();
                reconcile.Rebuild();
            }
        }, isProjection: true));

        reconcile.Run();

        Assert.Multiple(() =>
        {
            Assert.That(_ran, Is.EqualTo(new[] { "read", "draw", "draw" }));
            Assert.That(_log.Passes, Is.EqualTo(new[] { "Refresh: read, draw", "Rebuild: draw" }));
        });
    }

    [Test]
    public void AStepThatThrows_EndsThePass_AndTheNextPassStillRuns()
    {
        bool fail = true;
        Reconciliation reconcile = Of(Step("read"), new ReconcileStep("breaks", "Test", () =>
        {
            if (fail)
            {
                throw new InvalidOperationException("broken");
            }

            _ran.Add("breaks");
        }));

        Assert.Throws<InvalidOperationException>(reconcile.Run);
        fail = false;
        reconcile.Run();

        Assert.That(_ran, Is.EqualTo(new[] { "read", "read", "breaks" }));
    }

    private Reconciliation Of(params IReconcileStep[] steps) =>
        new(steps, () => new StepTimer(TimeProvider.System, _log));

    private ReconcileStep Step(string name, bool projection = false, Func<bool>? isDue = null) =>
        new(name, "Test", () => _ran.Add(name), projection, isDue);

    private sealed class RecordingLog : IStepLog
    {
        public List<string> Passes { get; } = [];

        public void Step(string? pass, StepTime step)
        {
        }

        public void Pass(string pass, TimeSpan took, IReadOnlyList<StepTime> steps) =>
            Passes.Add($"{pass}: {string.Join(", ", steps.Select(step => step.Name))}");

        public void Stall(TimeSpan lag, StepTime? step)
        {
        }
    }
}
