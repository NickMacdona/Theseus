using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Sessions;
using Theseus.Core.Stopping;
using Theseus.Launcher;

namespace Theseus.Tests.StandIn;

/// <summary>
/// The stand-in driven by the engine's own launch, registry, stop store and shipped hook, unchanged.
/// The launcher passes its own environment to the session, so the test sets the stand-in's
/// variables on this process for the duration and restores them after.
/// </summary>
[TestFixture]
[NonParallelizable]
public class StandInEngineTests
{
    private const string SessionId = "7a7a7a7a-1111-4222-8333-444455556666";

    private const string StopText = "Write your handoff, then exit.";

    private StandInSession _session = null!;
    private Dictionary<string, string?> _saved = [];

    [SetUp]
    public void SetUp() => _session = StandInSession.Create();

    [TearDown]
    public void TearDown()
    {
        foreach (KeyValuePair<string, string?> variable in _saved)
        {
            Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        }

        _session.Dispose();
    }

    [Test]
    public async Task Launch_ThroughTheRunnerIsTrackedAndStoppedByTheShippedHook()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        string settings = HookInstallation.Snippet(StandInSession.HookExecutable);
        Assert.That(HookInstallation.IsInstalled(settings), Is.True);
        File.WriteAllText(Path.Combine(_session.ClaudeHome, "settings.json"), settings);
        _session.WriteScenario("""{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""");
        SetVariables(_session.ProcessVariables());

        LaunchSpec spec = new(SessionId, LaunchMode.FirstRun, StandInSession.Executable, _session.WorkingDirectory,
            "engine-card", "Begin the work.", [Path.Combine(_session.Root, "extra")]);
        RecordingReporter reporter = new();
        ClaudeProcessRunner runner = new(new ProcessLauncher(), new SessionIdFactory(), new SystemClock());

        Task<ClaudeRunResult> run = Task.Run(() => runner.Run(spec, reporter));
        int pid = await reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
        _session.Adopt(pid);

        await _session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        LiveSession live = await _session.WaitForStatusAsync(SessionId, "busy");
        Assert.That((live.Pid, live.Name, live.Entrypoint, live.Cwd), Is.EqualTo((pid, "engine-card", "cli", _session.WorkingDirectory)));

        StopRequestStore store = new(new TheseusPaths(_session.DataDirectory, _session.ClaudeHome).StopRequestsDirectory);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        store.Write(new PendingStopRequest(SessionId, "sample-stream", "Sample stream", StopText, now, now.AddMinutes(10)));
        _session.SendRelease(SessionId);

        JsonObject block = await _session.WaitForReceivedAsync(SessionId, "the stop text", line => (string?)line["kind"] == "stop-block");
        Assert.That((string?)block["text"], Is.EqualTo(StopText));
        await _session.WaitForStatusAsync(SessionId, "idle");
        Assert.That(store.Delivered(SessionId)?.Text, Is.EqualTo(StopText));
        Assert.That(_session.HookRuns(SessionId).Where(line => (string?)line["event"] == "Stop").Select(line => (bool)line["payload"]!["stop_hook_active"]!),
            Is.EqualTo(new[] { false, true }));

        _session.SendExit(SessionId);
        ClaudeRunResult result = await run.WaitAsync(StandInSession.DefaultTimeout);

        Assert.That(result, Is.EqualTo(new ClaudeRunResult(SessionId, 0, false)));
        Assert.That(reporter.Reminted, Is.False);
        Assert.That(_session.ReadRegistry().Live, Is.Empty);
    }

    private void SetVariables(IReadOnlyDictionary<string, string?> variables)
    {
        foreach (KeyValuePair<string, string?> variable in variables)
        {
            _saved.TryAdd(variable.Key, Environment.GetEnvironmentVariable(variable.Key));
            Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        }
    }

    private sealed class RecordingReporter : ILaunchReporter
    {
        public TaskCompletionSource<int> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Reminted { get; private set; }

        void ILaunchReporter.Started(string sessionId, int claudeProcessId) => Started.TrySetResult(claudeProcessId);

        void ILaunchReporter.Reminted(string previousSessionId, string newSessionId, string reason) => Reminted = true;

        void ILaunchReporter.Failed(string reason) =>
            Started.TrySetException(new InvalidOperationException($"The launch failed: {reason}"));

        void ILaunchReporter.Exited(string sessionId, int exitCode, long durationMs)
        {
        }
    }
}
