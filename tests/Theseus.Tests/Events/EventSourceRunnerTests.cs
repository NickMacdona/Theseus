using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Theseus.Core.Events;
using Theseus.Core.Pack;

namespace Theseus.Tests.Events;

/// <summary>The runner over real processes from the events test pack. Every process is started windowless.</summary>
[TestFixture]
[NonParallelizable]
[CancelAfter(120_000)]
public class EventSourceRunnerTests
{
    private readonly ConcurrentQueue<EventLine> _lines = new();
    private readonly ConcurrentQueue<EventSourceStatus> _statuses = new();
    private ScriptedSource _source = null!;
    private EventSourceRunner? _runner;
    private string _watchLine = null!;
    private Func<EventLine, Task> _onLine = null!;

    [SetUp]
    public void SetUp()
    {
        _source = new ScriptedSource();
        _lines.Clear();
        _statuses.Clear();
        _watchLine = """{"type":"watch","cards":[]}""";
        _onLine = _ => Task.CompletedTask;
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_runner is not null)
        {
            await _runner.DisposeAsync();
        }

        _source.Dispose();
    }

    [Test]
    public async Task Start_SendsTheWatchListAndHandsOnEachLineTheSourcePlays()
    {
        Start("scripted");
        PullRequestState state = Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed));

        _source.Play(Pr.Line(state));

        await ScriptedSource.UntilAsync("the state line to be handed on", () => _lines.Count == 1);
        await ScriptedSource.UntilAsync("the watch line to be recorded", () => _source.WatchLines().Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(((EventLine.State)_lines.Single()).Value.SaysTheSameAs(state), Is.True);
            Assert.That(_source.WatchLines(), Is.EqualTo(new[] { _watchLine }));
            Assert.That(_runner!.Status, Is.EqualTo(new EventSourceStatus("scripted", EventSourceState.Running, "Running.", 0, 0)));
        });
    }

    [Test]
    public async Task WatchChanged_SendsTheListAgainOnlyWhenItDiffers()
    {
        string first = _watchLine;
        Start("scripted");
        await ScriptedSource.UntilAsync("the first watch line", () => _source.WatchLines().Count == 1);

        _runner!.WatchChanged();
        _runner.WatchChanged();
        _watchLine = """{"type":"watch","cards":[{"card":"card-one","branch":null,"repos":[],"pullRequests":["https://example.test/pr/1"]}]}""";
        _runner.WatchChanged();
        await ScriptedSource.UntilAsync("the changed watch line", () => _source.WatchLines().Count >= 2);
        _runner.WatchChanged();
        await Task.Delay(300);

        Assert.That(_source.WatchLines(), Is.EqualTo(new[] { first, _watchLine }));
    }

    [Test]
    public async Task Start_SkipsAndCountsLinesItCannotReadAndCarriesOn()
    {
        Start("scripted");

        _source.Play(
            "this is not JSON",
            """{"v":1,"type":"pr.review","pullRequest":{"id":1}}""",
            """{"v":9,"type":"pr.state"}""",
            Pr.Line(Pr.State()));

        await ScriptedSource.UntilAsync("the valid line after the bad ones", () => _lines.Count == 1);

        Assert.That(_runner!.Status.SkippedLines, Is.EqualTo(3));
        Assert.That(_runner.Status.State, Is.EqualTo(EventSourceState.Running));
        Assert.That(_source.StartedProcesses(), Has.Count.EqualTo(1), "a bad line must never cost the source its process");
    }

    [Test]
    public async Task Status_FollowsWhatTheSourceSaysOfItself()
    {
        Start("scripted");

        _source.Play(Pr.Status("degraded", "The host refused the token."));
        await ScriptedSource.UntilAsync("the source to be degraded", () => _runner!.Status.State == EventSourceState.Degraded);
        string degraded = _runner!.Status.Message;

        _source.Play(Pr.Status("ok", "Polling 3 pull requests."));
        await ScriptedSource.UntilAsync("the source to be running again", () => _runner.Status.State == EventSourceState.Running);

        Assert.That(degraded, Is.EqualTo("The host refused the token."));
        Assert.That(_runner.Status.Message, Is.EqualTo("Polling 3 pull requests."));
        Assert.That(_statuses.Select(status => status.State), Is.EqualTo(new[]
        {
            EventSourceState.Running, EventSourceState.Degraded, EventSourceState.Running,
        }));
    }

    [Test]
    public async Task Status_IsDegradedWhileALineCannotBeProcessedAndRunningOnceOneIs()
    {
        bool failing = true;
        _onLine = _ => failing ? throw new IOException("the ledger could not be written") : Task.CompletedTask;
        Start("scripted");

        _source.Play(Pr.Line(Pr.State()));
        await ScriptedSource.UntilAsync("the source to be degraded", () => _runner!.Status.State == EventSourceState.Degraded);
        string message = _runner!.Status.Message;
        failing = false;
        _source.Play(Pr.Line(Pr.State(minute: 1)));
        await ScriptedSource.UntilAsync("the source to be running again", () => _runner.Status.State == EventSourceState.Running);

        Assert.That(message, Is.EqualTo("A line it sent could not be processed: the ledger could not be written"));
        Assert.That(_source.StartedProcesses(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Start_StartsASourceAgainAfterItExitsAndSendsItTheWatchList()
    {
        _source.Play("#exit-once 4", Pr.Status("ok", "Back after a restart."));

        Start("scripted");

        await ScriptedSource.UntilAsync("the second start to report", () => _runner!.Status.Message == "Back after a restart.");
        await ScriptedSource.UntilAsync("the second start to be sent the watch list",
            () => _source.Recorded().Count > 0 && _source.Recorded()[^1] == _watchLine);

        EventSourceStatus restarting = _statuses.First(status => status.State == EventSourceState.Restarting);

        Assert.Multiple(() =>
        {
            Assert.That(_source.StartedProcesses(), Has.Count.EqualTo(2));
            Assert.That(restarting.Message, Is.EqualTo("It exited with code 4. Starting it again in 50 ms."));
            Assert.That(_runner!.Status, Is.EqualTo(new EventSourceStatus("scripted", EventSourceState.Running, "Back after a restart.", 0, 1)));
        });
    }

    [Test]
    public async Task Start_ReportsASourceThatKeepsExitingAtOnceAsFailedAndNeverSpins()
    {
        Start("quick-exit");

        await ScriptedSource.UntilAsync("the source to be reported as failed", () => _runner!.Status.State == EventSourceState.Failed);
        EventSourceStatus failed = _statuses.First(status => status.State == EventSourceState.Failed);
        int restartsBefore = _runner!.Status.Restarts;
        Stopwatch watched = Stopwatch.StartNew();
        await ScriptedSource.UntilAsync("it to be tried twice more", () => _runner.Status.Restarts >= restartsBefore + 2);
        TimeSpan twoMoreTook = watched.Elapsed;

        List<string> waits = [.. _statuses.Where(status => status.State == EventSourceState.Restarting)
            .Select(status => Regex.Match(status.Message, @"again in (\d+ ms)").Groups[1].Value)];

        Assert.Multiple(() =>
        {
            Assert.That(waits, Is.EqualTo(new[] { "50 ms", "100 ms" }), "each wait is double the one before");
            Assert.That(failed.Restarts, Is.EqualTo(3));
            Assert.That(failed.Message, Is.EqualTo(
                "It exited with code 3. It has exited 3 times in a row without staying up; trying again every 400 ms."));
            Assert.That(twoMoreTook, Is.GreaterThan(TimeSpan.FromMilliseconds(380)),
                "a failed source is tried again no sooner than the longest wait after its last try");
            Assert.That(_statuses.SkipWhile(status => status.State != EventSourceState.Failed).Select(status => status.State),
                Is.All.EqualTo(EventSourceState.Failed), "being tried again is not being well again");
        });
    }

    [Test]
    public async Task Start_ReportsACommandThatCannotBeStartedAndKeepsTrying()
    {
        PackEventSource ghost = new("ghost", _source.Manifest.Root, "theseus-no-such-command-anywhere", []);
        _runner = new EventSourceRunner(ghost, new PackProcessRunner(), _source.Options, () => _watchLine,
            (line, _) => _onLine(line), new Pr.Clock());
        _runner.StatusChanged += _statuses.Enqueue;

        _runner.Start();

        await ScriptedSource.UntilAsync("the source to be reported as failed", () => _runner.Status.State == EventSourceState.Failed);

        Assert.That(_statuses.First().State, Is.EqualTo(EventSourceState.Restarting));
        Assert.That(_statuses.First().Message, Does.StartWith("Could not start 'theseus-no-such-command-anywhere'"));
    }

    [Test]
    public async Task DisposeAsync_ClosesTheSourcesInputAndItExitsByItself()
    {
        Start("scripted");
        await ScriptedSource.UntilAsync("the source to start", () => _source.StartedProcesses().Count == 1);
        await ScriptedSource.UntilAsync("the source to be running", () => _runner!.Status.State == EventSourceState.Running);
        using Process? source = OwnedProcess.Open(_source.StartedProcesses()[0]);

        Stopwatch stopping = Stopwatch.StartNew();
        await _runner!.DisposeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(stopping.Elapsed, Is.LessThan(_source.Options.StopGrace), "it was asked, not killed after the grace period");
            Assert.That(ScriptedSource.HasExited(source), Is.True);
            Assert.That(_runner.Status.State, Is.EqualTo(EventSourceState.Stopped));
            Assert.That(_source.StartedProcesses(), Has.Count.EqualTo(1), "a stopped source is not started again");
        });
    }

    [Test]
    public async Task DisposeAsync_KillsASourceThatIgnoresItsInputClosing()
    {
        Start("deaf", _source.Options with { StopGrace = TimeSpan.FromMilliseconds(300) });
        await ScriptedSource.UntilAsync("the source to say which process it is", () => _runner!.Status.Message.StartsWith("process "));
        using Process? source = OwnedProcess.Open(int.Parse(_runner!.Status.Message["process ".Length..]));

        await _runner.DisposeAsync();

        Assert.That(ScriptedSource.HasExited(source), Is.True);
        Assert.That(_runner.Status.State, Is.EqualTo(EventSourceState.Stopped));
    }

    [Test]
    public async Task DisposeAsync_OfARunnerWaitingToRestartStartsNothingMore()
    {
        Start("quick-exit", _source.Options with { MaximumBackoff = TimeSpan.FromMinutes(5), InitialBackoff = TimeSpan.FromMinutes(5) });
        await ScriptedSource.UntilAsync("the source to be waiting", () => _runner!.Status.State == EventSourceState.Restarting);

        Stopwatch stopping = Stopwatch.StartNew();
        await _runner!.DisposeAsync();

        Assert.That(stopping.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
        Assert.That(_runner.Status, Is.EqualTo(new EventSourceStatus("quick-exit", EventSourceState.Stopped, "Stopped.", 0, 1)));
    }

    private void Start(string name, EventSourceOptions? options = null)
    {
        _runner = new EventSourceRunner(_source.Source(name), new PackProcessRunner(), options ?? _source.Options, () => _watchLine,
            async (line, _) =>
            {
                await _onLine(line);
                _lines.Enqueue(line);
            }, new Pr.Clock());
        _runner.StatusChanged += _statuses.Enqueue;
        _runner.Start();
    }
}
