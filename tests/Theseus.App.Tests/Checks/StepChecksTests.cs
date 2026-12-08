using Theseus.App.Services;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Worktrees;

namespace Theseus.Tests.Checks;

/// <summary>
/// The checks run off the window's thread and reach the cards only through it, queued, so a background thread never
/// waits on the window; a pass that cannot go on leaves no scratch worktree behind.
/// </summary>
[TestFixture]
public class StepChecksTests
{
    private string _records = string.Empty;
    private StepCheckRecordBook _book = null!;
    private RecordingScratch _scratch = null!;
    private RecordingLog _log = null!;
    private QueuedWindow _window = null!;
    private int _refreshes;
    private RefreshBatch _batch = null!;

    [SetUp]
    public void SetUp()
    {
        _records = Path.Combine(Path.GetTempPath(), $"theseus-step-checks-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_records);
        _book = new StepCheckRecordBook();
        _scratch = new RecordingScratch();
        _log = new RecordingLog();
        _window = new QueuedWindow();
        _refreshes = 0;
        _batch = new RefreshBatch(() => _refreshes++);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_records, recursive: true);

    [Test]
    public void TheCards_AreTouchedOnlyOnTheWindowsThread()
    {
        WindowOnlyCards cards = new WindowOnlyCards(_window);

        Checks(cards).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(cards.Calls, Is.GreaterThan(0));
            Assert.That(cards.CalledOffTheWindow, Is.False);
            Assert.That(_log.Failures, Is.Empty);
        });
    }

    [Test]
    public void AStartThatCannotGoOn_IsLogged_AndLeavesNoScratchWorktree()
    {
        Checks(new FailingCards(new InvalidOperationException("Review: Login could not be planned."))).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(_log.Failures, Has.Count.EqualTo(1));
            Assert.That(_scratch.Made, Is.EqualTo(new[] { "builder" }));
            Assert.That(_scratch.Removed, Is.EqualTo(new[] { "builder" }));
        });
    }

    [Test]
    public void AStartThatCannotGoOn_LeavesThePassStalled_SayingWhy()
    {
        Checks(new FailingCards(new InvalidOperationException("Review: Login could not be planned."))).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.That(_book.Of(_records).Read().StalledBecause, Is.EqualTo("Review: Login could not be planned."));
    }

    [Test]
    public void AnUnexpectedFailure_IsLoggedToo_RatherThanLostWithItsTask()
    {
        Checks(new FailingCards(new ArgumentException("A brief is required."))).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.That(_log.Failures.Select(failure => failure.Message), Is.EqualTo(new[] { "A brief is required." }));
    }

    [Test]
    public void TheCards_AreMadeInTheStepsOwnWorktree()
    {
        WindowOnlyCards cards = new WindowOnlyCards(_window);

        Checks(cards).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.That(cards.Folders, Is.EqualTo(new[] { @"C:\work\login\app", @"C:\work\login\app" }));
    }

    [Test]
    public void AStepWithNoWorktreeOfItsOwn_GetsNoScratchWorktree_AndSaysWhy()
    {
        Checks(new WindowOnlyCards(_window), code: null).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(_scratch.Made, Is.Empty);
            Assert.That(_log.Said, Has.Some.Contains("no git worktree of its own"));
        });
    }

    [Test]
    public void AFinishedPass_RemovesItsScratchWorktree()
    {
        Checks(new WindowOnlyCards(_window)).PassFinished("builder").Wait();

        Assert.That(_scratch.Removed, Is.EqualTo(new[] { "builder" }));
    }

    [Test]
    public void LeftoverScratchWorktrees_GoUnlessTheirPassIsUnderway()
    {
        _book.Of(_records).Begin();
        RecordingScratch retired = new RecordingScratch();

        Checks(new WindowOnlyCards(_window)).RemoveEndedScratch(retired).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(_scratch.Kept("builder"), Is.True, "its pass is under way");
            Assert.That(_scratch.Kept("ended"), Is.False);
            Assert.That(retired.Kept("anything"), Is.False);
        });
    }

    [Test]
    public void OnePassStarted_ReadsTheBoardOnce_HoweverManyCardsItMakesAndStarts()
    {
        Checks(new RefreshingCards(_batch)).Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(_log.Failures, Is.Empty);
            Assert.That(_refreshes, Is.EqualTo(1));
        });
    }

    [Test]
    public void AHeldCard_IsNotStarted_AndTheLogSaysWhatHoldsIt()
    {
        WindowOnlyCards cards = new WindowOnlyCards(_window);

        Checks(cards, hold: "Bug fixing is stopped: let it run by starting it, then Start again.").Asked("builder", onlyIfNeverChecked: false).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(cards.Calls, Is.Zero);
            Assert.That(_log.Said, Is.EqualTo(new[] { "not started: Bug fixing is stopped: let it run by starting it, then Start again." }));
        });
    }

    private StepChecks Checks(ICheckCards cards, string? code = @"C:\work\login\app", string? hold = null) =>
        new(key => key == "builder" ? new CheckStepFacts("builder", "Login", "login", _records, "main", string.Empty, DateTimeOffset.UnixEpoch) : null,
            _ => hold, _ => string.Empty, _book, cards, _ => code, _scratch, _log, _window, _batch);

    private sealed class QueuedWindow : IWindowThread
    {
        private readonly object _gate = new();

        public bool Inside { get; private set; }

        public Task<T> Run<T>(Func<T> work) => Task.Run(() =>
        {
            lock (_gate)
            {
                Inside = true;

                try
                {
                    return work();
                }
                finally
                {
                    Inside = false;
                }
            }
        });
    }

    private sealed class WindowOnlyCards(QueuedWindow window) : ICheckCards
    {
        public int Calls { get; private set; }

        public bool CalledOffTheWindow { get; private set; }

        public List<string> Folders { get; } = [];

        public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach, string brief)
        {
            Folders.Add(step.Worktree);

            return Called(role == WorkstreamRole.Reviewer ? "review" : "tests");
        }

        public bool IsRunning(string key)
        {
            Called(key);

            return false;
        }

        public string? Start(string key, string brief)
        {
            Called(key);

            return null;
        }

        public void Tell(string builder, string text, bool start) => Called(builder);

        public void Pause(string builder, string reason) => Called(builder);

        private string Called(string key)
        {
            Calls++;
            CalledOffTheWindow |= !window.Inside;

            return key;
        }
    }

    // As the board's cards do: a refresh for each card made and each card started.
    private sealed class RefreshingCards(RefreshBatch batch) : ICheckCards
    {
        public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach, string brief)
        {
            batch.Request();

            return role == WorkstreamRole.Reviewer ? "review" : "tests";
        }

        public bool IsRunning(string key) => false;

        public string? Start(string key, string brief)
        {
            batch.Request();

            return null;
        }

        public void Tell(string builder, string text, bool start) => batch.Request();

        public void Pause(string builder, string reason) => batch.Request();
    }

    private sealed class FailingCards(Exception failure) : ICheckCards
    {
        public string CardFor(CheckStepFacts step, WorkstreamRole role, IReadOnlyList<string> reach, string brief) => throw failure;

        public bool IsRunning(string key) => false;

        public string? Start(string key, string brief) => null;

        public void Tell(string builder, string text, bool start)
        {
        }

        public void Pause(string builder, string reason)
        {
        }
    }

    private sealed class RecordingScratch : IScratchWorktrees
    {
        private readonly HashSet<string> _there = ["builder", "ended", "anything"];

        public List<string> Made { get; } = [];

        public List<string> Removed { get; } = [];

        public bool Kept(string builder) => _there.Contains(builder);

        public bool Exists(string builder) => false;

        public string? Make(string builder, string code)
        {
            Made.Add(builder);

            return null;
        }

        public void Remove(string builder)
        {
            Removed.Add(builder);
            _there.Remove(builder);
        }

        public void RemoveAllBut(Func<string, bool> keep) => _there.RemoveWhere(builder => !keep(builder));
    }

    private sealed class RecordingLog : ICheckLog
    {
        public List<string> Said { get; } = [];

        public List<Exception> Failures { get; } = [];

        public void Did(string builder, string what) => Said.Add(what);

        public void Failed(string builder, Exception exception) => Failures.Add(exception);
    }
}
