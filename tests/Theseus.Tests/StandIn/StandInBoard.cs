using System.Diagnostics;
using Theseus.App.Features.Delivery;
using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;
using Theseus.Launcher;

namespace Theseus.Tests.StandIn;

/// <summary>
/// The board's side of a session, over a stand-in: the real mailbox, stop adapter, launch composer,
/// launcher runner, shipped hook and transcript follower, with nothing faked between them. Every
/// session it starts is killed on dispose.
/// </summary>
internal sealed class StandInBoard : IDisposable
{
    public const string Card = "sample-card";

    /// <summary>Delivered between tool calls, with a prompt, or as a session starts.</summary>
    public const string Note = "sample.note";

    /// <summary>Never delivered mid-turn: it waits for a prompt or a session start.</summary>
    public const string Quiet = "sample.quiet";

    private readonly List<int> _processes = [];
    private readonly List<Task<ClaudeRunResult>> _runs = [];
    private readonly TranscriptPumpParticipant _pump;

    public StandInBoard()
    {
        Session = StandInSession.Create();
        Paths = new TheseusPaths(Session.DataDirectory, Session.ClaudeHome);
        Kinds = new MessageKinds();
        Kinds.Register(new MessageKindInfo(Note, MessageUrgency.Normal, DeliverMidTurn: true));
        Kinds.Register(new MessageKindInfo(Quiet, MessageUrgency.Normal, DeliverMidTurn: false));
        Mailbox = new FileSessionMailbox(Paths.MailboxRoot, Kinds);
        Stops = new MailboxStopRequests(Mailbox, Paths, new SystemClock());
        Composer = new LaunchComposer(Paths, StandInSession.HookExecutable, new SystemClock());

        TranscriptFollower follower = new(Paths, Paths.TranscriptOffsetsFile);
        follower.Subscribe(new DeliveryConfirmation(Mailbox, () => DateTimeOffset.UtcNow));
        _pump = new TranscriptPumpParticipant(follower);
    }

    public StandInSession Session { get; }

    public TheseusPaths Paths { get; }

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public MailboxStopRequests Stops { get; }

    public LaunchComposer Composer { get; }

    /// <summary>The card the launches are made for, when a contributor under test reads it from the draft.</summary>
    public Workstream? Workstream { get; set; }

    public static string NewLaunchId() => Guid.NewGuid().ToString("N");

    /// <summary>Composes the launch the way the board does and runs it through the launcher's runner.</summary>
    public async Task<StandInLaunch> LaunchAsync(
        string sessionId,
        string prompt,
        LaunchMode mode = LaunchMode.FirstRun,
        string? forkFromSessionId = null,
        string? launchId = null,
        params ILaunchContributor[] contributors)
    {
        StandInLaunch launch = Start(Compose(sessionId, prompt, mode, forkFromSessionId, launchId, contributors));

        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);

        return launch;
    }

    public LaunchSpec Compose(
        string sessionId,
        string prompt,
        LaunchMode mode = LaunchMode.FirstRun,
        string? forkFromSessionId = null,
        string? launchId = null,
        params ILaunchContributor[] contributors)
    {
        LaunchSpec drafted = new(sessionId, mode, StandInSession.Executable, Session.WorkingDirectory, "engine-card", prompt, [])
        {
            ForkFromSessionId = forkFromSessionId,
        };

        LaunchDraft draft = Workstream is { } card
            ? new LaunchDraft(drafted, card, launchId ?? NewLaunchId())
            : new LaunchDraft(drafted, Card, launchId ?? NewLaunchId());

        return Composer.Compose(draft, [new StandInVariables(Session), .. contributors]);
    }

    /// <summary>Runs a composed launch without waiting for it to start, for a launch expected to fail.</summary>
    public StandInLaunch Start(LaunchSpec spec)
    {
        StandInReporter reporter = new();
        ClaudeProcessRunner runner = new(new WindowlessProcessLauncher(), new SessionIdFactory(), new SystemClock(),
            Path.Combine(Session.Root, "launch-args"));
        Task<ClaudeRunResult> run = Task.Run(() => runner.Run(spec, reporter));

        _runs.Add(run);
        reporter.Started.Task.ContinueWith(started =>
        {
            lock (_processes)
            {
                _processes.Add(started.Result);
            }
        }, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously);

        return new StandInLaunch(spec, reporter, run);
    }

    public async Task<SessionMessage> EnqueueAsync(string kind, string text, string? sessionId = null)
    {
        SessionMessage message = Kinds.Create(Card, sessionId, kind, text, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(10));

        await Mailbox.EnqueueAsync(message, CancellationToken.None);

        return message;
    }

    public DeliveryReceipt? Receipt(SessionMessage message) =>
        Mailbox.Delivered(Card).FirstOrDefault(receipt => receipt.Message.Id == message.Id);

    /// <summary>
    /// Pumps the session's transcript through the board's own refresh participant until the message's
    /// token has been read back and the mailbox says it was seen.
    /// </summary>
    public Task<DeliveryReceipt> PumpUntilSeenAsync(string sessionId, SessionMessage message) =>
        Session.WaitForAsync($"message {message.Id} to be confirmed as seen in the transcript of {sessionId}", () =>
        {
            Workstream card = new(Card, "Sample card", "#208DD7", false, Session.WorkingDirectory, [], "Carry on.", 0,
                "Doing", false, false, false, sessionId, [], null, DateTimeOffset.UtcNow);
            RecordingSurface surface = new();

            _pump.GatherAsync(new BoardSnapshot([card], [], DateTimeOffset.UtcNow), CancellationToken.None)
                .GetAwaiter().GetResult()(surface);

            Assert.That(surface.Notices, Is.Empty, "a transcript observer failed");

            return Receipt(message) is { SeenUtc: not null } seen ? seen : null;
        });

    public void Dispose()
    {
        int[] started;

        lock (_processes)
        {
            started = [.. _processes];
        }

        foreach (int processId in started)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);

                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(10_000);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
            }
        }

        Task.WhenAll(_runs).Wait(TimeSpan.FromSeconds(15));
        Session.Dispose();
    }

    /// <summary>
    /// The real launcher, asked for no window. The test host has no console for a child to share, so
    /// without this every session and wrapper started here opens a console window on the desktop.
    /// </summary>
    private sealed class WindowlessProcessLauncher : IProcessLauncher
    {
        private readonly ProcessLauncher _launcher = new();

        public IProcessHandle Start(ProcessStartRequest request) => _launcher.Start(request with { NoWindow = true });
    }

    /// <summary>What the stand-in needs to find its home and its scenario, added the way a feature adds a variable.</summary>
    private sealed class StandInVariables(StandInSession session) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft)
        {
            draft.Environment["THESEUS_CLAUDE_HOME"] = session.ClaudeHome;

            if (session.ScenarioPath is { } scenario)
            {
                draft.Environment["THESEUS_STANDIN_SCENARIO"] = scenario;
            }
        }
    }

    private sealed class RecordingSurface : IBoardSurface
    {
        public List<string> Notices { get; } = [];

        public void SetFacet(string cardKey, Theseus.Core.Cards.CardFacet facet)
        {
        }

        public void ClearFacet(string cardKey, string slot)
        {
        }

        public void Notice(string text) => Notices.Add(text);
    }
}

internal sealed record StandInLaunch(LaunchSpec Spec, StandInReporter Reporter, Task<ClaudeRunResult> Run)
{
    public string LaunchId => Spec.Environment[LaunchComposer.LaunchVariable];

    public Task<ClaudeRunResult> ResultAsync() => Run.WaitAsync(StandInSession.DefaultTimeout);
}

internal sealed class StandInReporter : ILaunchReporter
{
    private readonly Lock _gate = new();
    private readonly List<string> _failures = [];
    private readonly List<(string Previous, string Minted)> _reminted = [];
    private int _starts;

    public TaskCompletionSource<int> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Starts => Volatile.Read(ref _starts);

    public IReadOnlyList<string> Failures
    {
        get
        {
            lock (_gate)
            {
                return [.. _failures];
            }
        }
    }

    public IReadOnlyList<(string Previous, string Minted)> Reminted
    {
        get
        {
            lock (_gate)
            {
                return [.. _reminted];
            }
        }
    }

    void ILaunchReporter.Started(string sessionId, int claudeProcessId)
    {
        Interlocked.Increment(ref _starts);
        Started.TrySetResult(claudeProcessId);
    }

    void ILaunchReporter.Reminted(string previousSessionId, string newSessionId, string reason)
    {
        lock (_gate)
        {
            _reminted.Add((previousSessionId, newSessionId));
        }
    }

    void ILaunchReporter.Failed(string reason)
    {
        lock (_gate)
        {
            _failures.Add(reason);
        }

        Started.TrySetException(new InvalidOperationException($"The launch failed: {reason}"));
    }

    void ILaunchReporter.Exited(string sessionId, int exitCode, long durationMs)
    {
    }
}
