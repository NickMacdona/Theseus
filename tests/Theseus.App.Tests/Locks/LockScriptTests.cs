using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Theseus.App.Services;
using Theseus.Model.Abstractions;
using Theseus.Model.Attention;
using Theseus.Model.Locks;
using Theseus.Model.Mcp;
using Theseus.Model.Sessions;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Locks;

/// <summary>
/// The client script under Git Bash against a real Theseus lock server on a free port: what sessions
/// will actually run.
/// </summary>
[TestFixture]
public class LockScriptTests
{
    private const string GitBash = @"C:\Program Files\Git\bin\bash.exe";

    private string _directory = string.Empty;
    private McpHttpServer _server = null!;
    private LockBook _book = null!;
    private string _url = string.Empty;

    [SetUp]
    public void SetUp()
    {
        if (!File.Exists(GitBash))
        {
            Assert.Ignore("Git Bash is not installed here.");
        }

        _directory = Path.Combine(Path.GetTempPath(), $"theseus-lock-script-{Guid.NewGuid():N}");
        _book = new LockBook(
            new LockStateStore(Path.Combine(_directory, "locks.json")),
            new LockHistory(Path.Combine(_directory, "locks-history.jsonl")),
            new RegistryLockLiveness(new ProcessProbe(), new NoSessions(), new SystemClock()),
            new SystemClock());

        int port = FreePort();
        McpHandler handler = new McpHandler(new WorkLog(Path.Combine(_directory, "work.jsonl")), () => [], _ => null, () => DateTimeOffset.UtcNow);

        _server = new McpHttpServer(handler, port, new LocalRequestGate(), new LockHttpApi(_book, () => DateTimeOffset.UtcNow));
        Assert.That(_server.Start(), Is.True);
        _url = $"http://localhost:{port}/locks";
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void Run_TakesTheLockRunsTheCommandAndReleasesIt()
    {
        (int exitCode, string? output) = Script("run \"Legacy job migration\" \"PersistenceTests.Jobs\" -- bash -c 'exit 7'");

        Assert.That(exitCode, Is.EqualTo(7), output);
        Assert.That(output, Does.Contain("LOCK HELD"));
        Assert.That(_book.Snapshot(), Is.Empty);

        IEnumerable<LockEventKind> kinds = new LockHistory(Path.Combine(_directory, "locks-history.jsonl")).Read().Select(lockEvent => lockEvent.Kind);
        Assert.That(kinds, Is.EqualTo(new[] { LockEventKind.Requested, LockEventKind.Granted, LockEventKind.Attached, LockEventKind.Released }));
    }

    [Test]
    public void Run_RefusesAtOnceWhenBusy_AndLeavesNoTicketBehind()
    {
        HoldTestsLock();

        (int exitCode, string? output) = Script("run \"KITE-1190\" \"Api.Contacts.Tests\" -- bash -c 'exit 0'");

        Assert.That(exitCode, Is.EqualTo(1), output);
        Assert.That(output, Does.Contain("LOCK BUSY"));
        Assert.That(output, Does.Contain("Legacy job migration"));
        Assert.That(_book.Snapshot(), Has.Count.EqualTo(1));
    }

    [Test]
    public void WaitThenRunWithToken_RunsUnderTheGrantedLock()
    {
        (int waitCode, string? waitOutput) = Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 30");

        Assert.That(waitCode, Is.Zero, waitOutput);

        string token = waitOutput.Split("Token: ")[1].Split('\n')[0].Trim();
        (int runCode, string? runOutput) = Script($"run --token {token} -- bash -c 'exit 0'");

        Assert.That(runCode, Is.Zero, runOutput);
        Assert.That(_book.Snapshot(), Is.Empty);
    }

    [Test]
    public void Status_ShowsTheHolder()
    {
        HoldTestsLock();

        (int _, string? output) = Script("status");

        Assert.That(output, Does.Contain("tests: HELD by Legacy job migration for PersistenceTests.Jobs"));
        Assert.That(output, Does.Contain("dev-stack: free"));
    }

    [Test]
    public void TheseusNotRunning_RefusesWithoutWaiting()
    {
        _url = "http://localhost:1/locks";

        (int exitCode, string? output) = Script("run \"KITE-1190\" \"Api.Contacts.Tests\" -- bash -c 'exit 0'");

        Assert.That(exitCode, Is.EqualTo(1), output);
        Assert.That(output, Does.Contain("THESEUS NOT REACHABLE"));
    }

    /// <summary>
    /// The reason is read out of Theseus's status file with sed. Its back-references were once
    /// written as a raw control character, so every reason came out as "stopped unexpectedly" with a
    /// blank time, whatever the file said. Waits one poll (15 s) to reach the announcement.
    /// </summary>
    [TestCase("\"stoppedUtc\": \"2026-11-10T08:20:15+00:00\"", "it was closed at 08:20 UTC")]
    [TestCase("\"stoppedUtc\": null", "it stopped unexpectedly, having started at 07:05 UTC")]
    public void TheseusNotRunning_WhileWaiting_SaysWhyFromItsStatusFile(string stopped, string reason)
    {
        _url = "http://localhost:1/locks";
        string localAppData = Path.Combine(_directory, "LocalAppData");
        Directory.CreateDirectory(Path.Combine(localAppData, "Theseus"));
        File.WriteAllText(Path.Combine(localAppData, "Theseus", "status.json"),
            "{\n  \"processId\": 999999,\n  \"startedUtc\": \"2026-11-10T07:05:00+00:00\",\n  " + stopped + "\n}\n");

        (int exitCode, string? output) = Script("run \"Release checks\" \"Contacts.Tests\" -- bash -c 'exit 0'",
            new Dictionary<string, string>
            {
                ["LOCALAPPDATA"] = localAppData.Replace('\\', '/'),
                ["NDC_TEST_LOCK_WAIT"] = "1",
            });

        Assert.That(exitCode, Is.EqualTo(1), output);
        Assert.That(output, Does.Contain($"Theseus is not running ({reason})"));
    }

    [Test]
    public void AnOldStyleLockWhoseHolderHasGone_IsClearedAndDoesNotBlock()
    {
        Directory.CreateDirectory(LegacyLockDirectory);
        File.WriteAllText(Path.Combine(LegacyLockDirectory, "holder"), "who:     Old run\npid:     999999\nmode:    run\n");

        (int exitCode, string? output) = Script("run \"KITE-1190\" \"Api.Contacts.Tests\" -- bash -c 'exit 0'");

        Assert.That(exitCode, Is.Zero, output);
        Assert.That(Directory.Exists(LegacyLockDirectory), Is.False);
    }

    [Test]
    public void AQueuedWait_PrintsItsTokenAndHowToLeave_AndLeaveByNameTakesItOut()
    {
        HoldTestsLock();

        (int waitCode, string? waitOutput) = Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 1");

        Assert.That(waitCode, Is.EqualTo(1), waitOutput);
        Assert.That(waitOutput, Does.Contain("QUEUED for the tests lock. Token: "));
        Assert.That(waitOutput, Does.Contain("leave \"KITE-1190\" \"Api.Contacts.Tests\""));
        Assert.That(_book.Snapshot(), Has.Count.EqualTo(2), "a wait that runs out keeps its place");

        (int leaveCode, string? leaveOutput) = Script("leave \"KITE-1190\" \"Api.Contacts.Tests\"");

        Assert.That(leaveCode, Is.Zero, leaveOutput);
        Assert.That(leaveOutput, Does.Contain("Left the queue"));
        Assert.That(_book.Snapshot().Single().Who, Is.EqualTo("Legacy job migration"));
    }

    [Test]
    public void AWaitRunAgain_KeepsItsPlace_WithTheTokenItWasFirstGiven()
    {
        HoldTestsLock();
        (int _, string first) = Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 1");
        string token = first.Split("Token: ")[1].Split('\n')[0].Trim();

        (int code, string again) = Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 1");

        Assert.That(code, Is.EqualTo(1), again);
        Assert.That(again, Does.Contain($"Token: {token}"));
        Assert.That(_book.Snapshot(), Has.Count.EqualTo(2), "still one place, not two");
    }

    [Test]
    public void AnotherCaller_AskingWithTheSameNames_IsNotGivenTheToken()
    {
        HoldTestsLock();
        Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 1");
        string elsewhere = Path.Combine(_directory, "other-tokens").Replace('\\', '/');

        (int code, string output) = Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 1",
            new Dictionary<string, string> { ["THESEUS_LOCK_TOKENS_DIR"] = elsewhere });

        Assert.That(code, Is.EqualTo(2), output);
        Assert.That(output, Does.Contain("only whoever asked first has its token"));
    }

    [Test]
    public void AQueuedWait_ReleasedByItsToken_LeavesTheQueue()
    {
        HoldTestsLock();
        (int _, string? waitOutput) = Script("wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 1");
        string token = waitOutput.Split("Token: ")[1].Split('\n')[0].Trim();

        (int code, string? output) = Script($"release {token}");

        Assert.That(code, Is.Zero, output);
        Assert.That(_book.Snapshot(), Has.Count.EqualTo(1));
    }

    [Test]
    public void InterruptingAWait_GivesThePlaceUp()
    {
        HoldTestsLock();
        string script = Path.Combine(new SourceTree().Root, "tools", "locks", "ndc-test-lock.sh").Replace('\\', '/');

        (int code, string? output) = Bash(
            $"out=$(mktemp); \"{script}\" wait \"KITE-1190\" \"Api.Contacts.Tests\" --wait 120 >\"$out\" 2>&1 & waiter=$!; " +
            "for i in $(seq 1 400); do grep -q QUEUED \"$out\" && break; sleep 0.1; done; " +
            "kill -TERM $waiter; wait $waiter; echo \"exit=$?\"; cat \"$out\"; rm -f \"$out\"");

        Assert.That(output, Does.Contain("QUEUED"), output);
        Assert.That(output, Does.Contain("exit=143"), output);
        Assert.That(_book.Snapshot().Single().Who, Is.EqualTo("Legacy job migration"), "the interrupted wait left the queue");
    }

    [Test]
    public void Leave_NeverReleasesAHeldLock()
    {
        LockAnswer answer = _book.Request(new LockRequest(LockNames.Tests, "KITE-1190", "Api.Contacts.Tests", HoldMode.Process,
            Path.GetTempPath().TrimEnd('\\').Replace('\\', '/')));

        Assert.That(answer.Status, Is.EqualTo(LockStatus.Granted));
        Assert.That(_book.Leave(new LockRequest(LockNames.Tests, "KITE-1190", "Api.Contacts.Tests", HoldMode.Process,
            Path.GetTempPath().TrimEnd('\\').Replace('\\', '/'))).Status, Is.EqualTo(LockStatus.Refused));
        Assert.That(_book.Snapshot(), Has.Count.EqualTo(1));
    }

    [Test]
    public void Acquire_IsGone()
    {
        (int exitCode, string? output) = Script("acquire \"Someone\" \"Something\"");

        Assert.That(exitCode, Is.EqualTo(2));
        Assert.That(output, Does.Contain("lock_acquire"));
    }

    [Test]
    public void Run_SendsItsCommand_SoABuildRunsBesideASqlSuite_AndItsExitIsRecorded()
    {
        LockAnswer suite = _book.Request(new LockRequest(string.Empty, "suite", "PersistenceTests", HoldMode.Process,
            Scope: [new ResourceClaim(ResourceTable.SqlContainers, 1)]));
        _book.Attach(suite.Token!, Environment.ProcessId);

        (int exitCode, string? output) = Script("run \"Build card\" \"sln build\" -- bash -c 'exit 4; dotnet build Fabrikam.sln'",
            new Dictionary<string, string> { ["THESEUS_CARD"] = "build-card", ["THESEUS_SESSION_ID"] = "session-9" });

        Assert.That(exitCode, Is.EqualTo(4), output);
        Assert.That(output, Does.Contain("LOCK HELD (cpu-build + worktree:"));
        RunResult run = _book.RecentRuns().Single();
        Assert.That(run.ExitCode, Is.EqualTo(4));
        Assert.That(run.Card, Is.EqualTo("build-card"));
        Assert.That(run.Command, Does.Contain("dotnet build Fabrikam.sln"));
    }

    [Test]
    public void Run_WithoutTheSeparator_RunsTheWholeCommand_AsItAlwaysHas()
    {
        (int exitCode, string? output) = Script("run \"Old caller\" \"suite\" bash -c 'exit 6' -- ignored");

        Assert.That(exitCode, Is.EqualTo(6), output);
        Assert.That(_book.RecentRuns().Single().Command, Does.StartWith("bash -c"));
    }

    [Test]
    public void Steps_RunsEachCommandUnderItsOwnHold_AndStopsAtTheFirstFailure()
    {
        (int exitCode, string? output) = Script("steps \"Seq card\" \"build then suites\" -- bash -c 'exit 0' ::: bash -c 'exit 3' ::: bash -c 'exit 0'");

        Assert.That(exitCode, Is.EqualTo(3), output);
        Assert.That(output, Does.Contain("STEP 1 of 3").And.Contain("STEP 2 of 3").And.Not.Contain("STEP 3 of 3"));
        Assert.That(_book.RecentRuns().Select(run => run.ExitCode), Is.EqualTo(new[] { 0, 3 }));
        Assert.That(_book.Snapshot(), Is.Empty);
    }

    private string LegacyLockDirectory => Path.Combine(_directory, "kite-test.lock");

    private void HoldTestsLock()
    {
        LockAnswer answer = _book.Request(new LockRequest(LockNames.Tests, "Legacy job migration", "PersistenceTests.Jobs", HoldMode.Process));
        _book.Attach(answer.Token!, Environment.ProcessId);
    }

    private (int ExitCode, string Output) Script(string arguments, IReadOnlyDictionary<string, string>? environment = null)
    {
        string script = Path.Combine(new SourceTree().Root, "tools", "locks", "ndc-test-lock.sh").Replace('\\', '/');

        return Bash($"\"{script}\" {arguments}", environment);
    }

    private (int ExitCode, string Output) Bash(string commandLine, IReadOnlyDictionary<string, string>? environment = null)
    {
        ProcessStartInfo start = new ProcessStartInfo(GitBash)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = _directory.Length > 0 && Directory.Exists(_directory) ? _directory : Path.GetTempPath(),
        };

        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(commandLine);
        start.Environment["THESEUS_LOCKS_URL"] = _url;
        start.Environment["THESEUS_LOCK_TOKENS_DIR"] = Path.Combine(_directory, "lock-tokens").Replace('\\', '/');
        start.Environment["NDC_TEST_LOCK_DIR"] = LegacyLockDirectory.Replace('\\', '/');

        foreach ((string? name, string? value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();

        Assert.That(process.WaitForExit(TimeSpan.FromSeconds(60)), Is.True, "the script did not finish");

        return (process.ExitCode, output.Result + error.Result);
    }

    private static int FreePort()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);

        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    private sealed class NoSessions : IClaudeSessionRegistry
    {
        public SessionRegistrySnapshot Read() => SessionRegistrySnapshot.Empty;
    }
}
