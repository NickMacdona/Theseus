using System.Diagnostics;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Launcher;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.PackLaunch;

/// <summary>
/// One short print-mode turn of the real Claude Code, launched the way the board launches: never run
/// unless asked for by name or by <c>TestCategory=Live</c>. Inputs come from the environment only:
/// <c>THESEUS_LIVE_CLAUDE</c>, the full path of the real executable (the locator's rules when unset),
/// and <c>THESEUS_LIVE_PACK</c>, a pack directory whose launcher and guards the launch then carries.
/// </summary>
[TestFixture]
[Category("Live")]
[Explicit("Runs the real Claude Code and spends tokens.")]
[NonParallelizable]
public class LiveClaudeSmokeTests
{
    private const string Card = "live-smoke";
    private const string Kind = "live.note";
    private const string Model = "haiku";

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    private string _root = string.Empty;
    private string _unique = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _unique = Guid.NewGuid().ToString("N");
        _root = Path.Combine(Path.GetTempPath(), $"theseus-live-{_unique}");
    }

    [TearDown]
    public void TearDown()
    {
        // Claude Code makes a project folder for the working directory even when it keeps no transcript.
        string projects = Path.Combine(
            Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } home
                ? home
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
            "projects");

        if (Directory.Exists(projects))
        {
            foreach (string folder in Directory.EnumerateDirectories(projects, $"*{_unique}*"))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        for (int attempt = 1; Directory.Exists(_root); attempt++)
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && attempt < 40)
            {
                Thread.Sleep(250);
            }
        }
    }

    [Test]
    public async Task Launch_OfTheRealClaudeCodeHandsOverAQueuedMessageAndRecordsItsStart()
    {
        string claude = RealClaude();
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        PackManifest? pack = Pack();

        string work = Path.Combine(_root, "work");
        Directory.CreateDirectory(work);
        TheseusPaths paths = new(Path.Combine(_root, "data"), Path.Combine(_root, "claude-home"));
        MessageKinds kinds = new();
        kinds.Register(new MessageKindInfo(Kind, MessageUrgency.Normal, DeliverMidTurn: false));
        FileSessionMailbox mailbox = new(paths.MailboxRoot, kinds);

        SessionMessage queued = kinds.Create(Card, null, Kind, "A note queued before the session started.", DateTimeOffset.UtcNow, TimeSpan.FromMinutes(10));
        await mailbox.EnqueueAsync(queued, CancellationToken.None);

        string sessionId = new SessionIdFactory().Create();
        string launchId = Guid.NewGuid().ToString("N");
        string ancestry = Path.Combine(_root, "ancestry.txt");

        List<ILaunchContributor> contributors = [new AncestryProbe(_root, ancestry)];

        if (pack?.Launcher is { } launcher)
        {
            contributors.Add(new PackLauncherContributor(launcher));
        }

        if (pack is { Guards.Count: > 0 })
        {
            contributors.Add(new GuardHookContributor(pack.Guards));
        }

        LaunchSpec drafted = new(sessionId, LaunchMode.FirstRun, claude, work, "theseus-live-smoke", "Reply with the one word: ready.", [])
        {
            ExtraArguments = ["-p", "--model", Model, "--no-session-persistence", "--setting-sources", "project", "--strict-mcp-config"],
        };
        LaunchSpec spec = new LaunchComposer(paths, StandInSession.HookExecutable, new SystemClock())
            .Compose(new LaunchDraft(drafted, Card, launchId), contributors);

        LiveReporter reporter = new();
        LiveProcessLauncher processes = new();
        ClaudeRunResult result = await Task.Run(() =>
                new ClaudeProcessRunner(processes, new SessionIdFactory(), new SystemClock(), Path.Combine(_root, "launch-args")).Run(spec, reporter))
            .WaitAsync(Limit);

        DeliveryReceipt? receipt = mailbox.Delivered(Card).SingleOrDefault(delivered => delivered.Message.Id == queued.Id);
        SessionSeen? seen = new SessionsSeen(paths.SessionsSeenDirectory).Find(launchId);
        string[] chain = File.Exists(ancestry) ? File.ReadAllLines(ancestry) : [];

        TestContext.Out.WriteLine($"Executable: {claude}");
        TestContext.Out.WriteLine($"Started process: {reporter.StartedImage}; exit code {result.ExitCode}");
        TestContext.Out.WriteLine($"Receipt: {receipt?.HookEvent ?? "none"}; session start seen: {seen?.SessionId ?? "none"}");
        TestContext.Out.WriteLine($"Hook ancestry: {string.Join(" < ", chain)}");

        Assert.Multiple(() =>
        {
            Assert.That(result.ExitCode, Is.Zero, $"Claude Code failed. stderr: {processes.StandardError}");
            Assert.That(receipt, Is.Not.Null, "the board's hook did not hand the queued message over");
            Assert.That(receipt?.SessionId, Is.EqualTo(sessionId));
            Assert.That(receipt?.HookEvent, Is.AnyOf(HookEvents.SessionStart, HookEvents.UserPromptSubmit));
            Assert.That(seen?.SessionId, Is.EqualTo(sessionId), "no SessionStart receipt names the session");
            Assert.That(seen?.CardKey, Is.EqualTo(Card));
        });

        if (pack?.Launcher is { } wrapper)
        {
            string wrapperImage = Path.GetFileNameWithoutExtension(wrapper.Command);
            int claudeAt = Array.FindIndex(chain, name => name.Equals("claude", StringComparison.OrdinalIgnoreCase));

            Assert.Multiple(() =>
            {
                Assert.That(reporter.StartedImage, Is.EqualTo(wrapperImage).IgnoreCase, "the launcher started the wrapper, not Claude Code");
                Assert.That(claudeAt, Is.GreaterThanOrEqualTo(0), "the session's hook did not run under Claude Code");
                Assert.That(chain.Skip(claudeAt + 1).FirstOrDefault(), Is.EqualTo(wrapperImage).IgnoreCase,
                    "Claude Code was started by the wrapper");
            });
        }
        else
        {
            Assert.That(reporter.StartedImage, Is.EqualTo("claude").IgnoreCase, "with no pack the launcher starts Claude Code itself");
        }
    }

    private static string RealClaude()
    {
        if (Environment.GetEnvironmentVariable("THESEUS_LIVE_CLAUDE") is { Length: > 0 } configured)
        {
            Assume.That(File.Exists(configured), $"THESEUS_LIVE_CLAUDE names {configured}, which does not exist");

            return configured;
        }

        ClaudeLocation found = new ClaudeLocator().Find();
        Assume.That(found.Path, Is.Not.Null, found.Failure);

        return found.Path!;
    }

    private static PackManifest? Pack()
    {
        if (Environment.GetEnvironmentVariable("THESEUS_LIVE_PACK") is not { Length: > 0 } directory)
        {
            return null;
        }

        PackBinding binding = PackLoader.Load(directory);

        if (binding is PackBinding.Invalid invalid)
        {
            Assert.Fail($"THESEUS_LIVE_PACK is not a valid pack: {string.Join(" ", invalid.Errors.Select(error => $"[{error.JsonPath}] {error.Message}"))}");
        }

        return ((PackBinding.Loaded)binding).Manifest;
    }

    /// <summary>
    /// A hook that writes the names of the processes above it, one per line, to a file: how the
    /// wrapper is seen to have started Claude Code without reading its environment or arguments.
    /// </summary>
    private sealed class AncestryProbe : ILaunchContributor
    {
        private readonly LaunchHook _hook;

        public AncestryProbe(string root, string output)
        {
            string script = Path.Combine(root, "Write-Ancestry.ps1");
            File.WriteAllText(script, """
                param([string] $Output)
                $names = @()
                $current = Get-CimInstance Win32_Process -Filter "ProcessId=$PID"
                for ($depth = 0; $current -and $depth -lt 8; $depth++) {
                    $current = Get-CimInstance Win32_Process -Filter "ProcessId=$($current.ParentProcessId)"
                    if ($current) { $names += [System.IO.Path]::GetFileNameWithoutExtension($current.Name) }
                }
                [System.IO.File]::WriteAllLines($Output, [string[]] $names)
                """);

            _hook = new LaunchHook(HookEvents.SessionStart, null, GuardCommandLine.For(new PackGuard("live-ancestry", root,
                HookEvents.SessionStart, null, "powershell", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, output])));
        }

        public void Contribute(LaunchDraft draft) => draft.Hooks.Add(_hook);
    }

    private sealed class LiveReporter : ILaunchReporter
    {
        public string? StartedImage { get; private set; }

        public void Started(string sessionId, int claudeProcessId)
        {
            using Process process = Process.GetProcessById(claudeProcessId);
            StartedImage = process.ProcessName;
        }

        public void Reminted(string previousSessionId, string newSessionId, string reason)
        {
        }

        public void Failed(string reason) => Assert.Fail($"The launch failed: {reason}");

        public void Exited(string sessionId, int exitCode, long durationMs)
        {
        }
    }

    /// <summary>
    /// Windowless, with standard input closed so print mode does not wait on it, and output kept for a
    /// failure message. The variables that mark a process as running inside a session are removed.
    /// </summary>
    private sealed class LiveProcessLauncher : IProcessLauncher
    {
        private readonly System.Text.StringBuilder _error = new();

        public string StandardError
        {
            get
            {
                lock (_error)
                {
                    return _error.ToString();
                }
            }
        }

        public IProcessHandle Start(ProcessStartRequest request)
        {
            ProcessStartInfo start = new(request.ExecutablePath)
            {
                WorkingDirectory = request.WorkingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            foreach (string argument in request.Arguments)
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment.Remove("CLAUDECODE");
            start.Environment.Remove("CLAUDE_CODE_SESSION_ID");

            foreach (KeyValuePair<string, string> variable in request.Environment)
            {
                start.Environment[variable.Key] = variable.Value;
            }

            Process process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {request.ExecutablePath}.");
            process.ErrorDataReceived += (_, line) =>
            {
                lock (_error)
                {
                    _error.AppendLine(line.Data);
                }
            };
            process.OutputDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            process.BeginOutputReadLine();
            process.StandardInput.Close();

            return new Handle(process);
        }

        private sealed class Handle(Process process) : IProcessHandle
        {
            public int ProcessId => process.Id;

            public int WaitForExit()
            {
                if (!process.WaitForExit(Limit))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                }

                return process.ExitCode;
            }

            public void Dispose() => process.Dispose();
        }
    }
}
