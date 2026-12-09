using System.Diagnostics;
using System.IO;
using Theseus.Core.Abstractions;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Messaging;
using Theseus.Core.Settings;
using Theseus.Core.Stopping;
using Theseus.Core.Terminal;

namespace Theseus.App.Services;

/// <summary>
/// Opens tabs. It mints the session identifier before the terminal starts, which is what makes a
/// session resumable tomorrow, and records every attempt whether or not it succeeds.
/// </summary>
public sealed class LaunchCoordinator : IAsyncDisposable
{
    private readonly LaunchPipeServer _pipe;
    private readonly RunRecordingLaunchSink _sink;
    private readonly ITerminalResolver _terminals;
    private readonly IClaudeLocator _claude;
    private readonly ISessionIdFactory _sessionIds;
    private readonly IRunLog _runs;
    private readonly string _pipeName;
    private readonly string _launcherPath;
    private readonly string _projectsDirectory;
    private readonly ISettingsStore _settings;
    private readonly ISystemClock _clock;
    private readonly Action<string, string, Guid>? _ticketIssued;

    /// <summary>Creates the coordinator and starts listening for shims.</summary>
    public LaunchCoordinator(
        ILaunchEventSink sink,
        ITerminalResolver terminals,
        IClaudeLocator claude,
        ISessionIdFactory sessionIds,
        IRunLog runs,
        ISystemClock clock,
        string pipeName,
        string launcherPath,
        string projectsDirectory,
        ISettingsStore settings,
        Action<string, string, Guid>? ticketIssued = null)
    {
        _sink = new RunRecordingLaunchSink(sink, runs, clock, ticketIssued);
        _terminals = terminals;
        _claude = claude;
        _sessionIds = sessionIds;
        _runs = runs;
        _pipeName = pipeName;
        _launcherPath = launcherPath;
        _projectsDirectory = projectsDirectory;
        _settings = settings;
        _clock = clock;
        _ticketIssued = ticketIssued;

        _pipe = new LaunchPipeServer(pipeName, _sink, clock);
        _pipe.Start();
    }

    /// <summary>The launcher sessions are started with.</summary>
    public string LauncherPath => _launcherPath;

    /// <summary>
    /// Finishes every launch: registers the board's hook for it, names the card in its environment
    /// and runs the contributors. Null starts sessions with none of that, as before it existed.
    /// </summary>
    public LaunchComposer? Composer { get; set; }

    /// <summary>What features add to every launch. Only read when there is a <see cref="Composer"/>.</summary>
    public IReadOnlyList<ILaunchContributor> Contributors { get; set; } = [];

    /// <summary>What features need done before a card is launched. Run by <see cref="PrepareAsync"/>.</summary>
    public IReadOnlyList<ILaunchPreparer> Preparers { get; set; } = [];

    /// <summary>
    /// A reason no launch may be attempted that has nothing to do with this machine, such as a
    /// configured pack that failed validation. Reported ahead of everything else.
    /// </summary>
    public string? Blocked { get; set; }

    /// <summary>The <c>--allowedTools</c> value every launch that reaches the tool server carries.</summary>
    public string? AllowedTools { get; set; }

    /// <summary>Whether everything a launch needs was found on this machine.</summary>
    public bool CanLaunch => Impediment is null;

    /// <summary>Why a launch is impossible, when it is.</summary>
    public string? Impediment
    {
        get
        {
            if (Blocked is { } blocked)
            {
                return blocked;
            }

            if (_claude.Locate() is null)
            {
                return _claude.Find().Failure
                       ?? throw new InvalidOperationException("The Claude Code locator found nothing and gave no reason.");
            }

            if (_terminals.Resolve().Source == TerminalSource.None)
            {
                return "Windows Terminal could not be found.";
            }

            if (!File.Exists(_launcherPath))
            {
                return $"The launcher shim is missing from {_launcherPath}.";
            }

            return Composer is { } composer && !File.Exists(composer.HookExecutablePath)
                ? $"The session hook is missing from {composer.HookExecutablePath}."
                : null;
        }
    }

    /// <summary>
    /// Makes the <c>--mcp-config</c> value for a session, once the session time server is listening.
    /// Null means it is not, and sessions start without it rather than pointed at nothing.
    /// </summary>
    public Func<string, string?>? McpConfigFor { get; set; }

    /// <summary>Why the last <see cref="Launch"/> failed to open its tab, when the terminal refused it.</summary>
    public string? LastRefusal { get; private set; }

    /// <summary>
    /// Runs every preparer for one card, off the calling thread. Await it before <see cref="Launch"/>;
    /// a card it refuses is not launched.
    /// </summary>
    /// <returns>Why the card is not launched, or null when it may be.</returns>
    public Task<string?> PrepareAsync(Workstream workstream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        IReadOnlyList<ILaunchPreparer> preparers = Preparers;

        if (preparers.Count == 0)
        {
            return Task.FromResult<string?>(null);
        }

        return Task.Run(async () =>
        {
            string? refusal;

            try
            {
                refusal = await LaunchPreparers.PrepareAsync(preparers, workstream, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The caller is a press of Start with nobody awaiting it: the failure is the card's refusal, shown where the owner looks.
                TheseusLog.Error(exception, "Preparing the launch of {Workstream} failed", workstream.Key);
                refusal = $"preparing it failed: {exception.Message}";
            }

            if (refusal is null)
            {
                return null;
            }

            TheseusLog.Warning("The launch of {Workstream} was refused while it was prepared: {Reason}", workstream.Key, refusal);

            return StartNotice.NotPrepared(workstream.Title, refusal);
        }, cancellationToken);
    }

    /// <summary>Opens a tab for one workstream and records the attempt.</summary>
    /// <returns>The session identifier the tab was started under, or null if it could not start.</returns>
    /// <param name="startMode">
    /// Resume the last conversation or start fresh from the handoff. Null means the board's default.
    /// </param>
    /// <param name="forkFromSessionId">
    /// The session to fork. The new session runs under a new identifier with that one's conversation,
    /// and the workstream's working directory has to be the one that session runs in.
    /// </param>
    public string? Launch(Workstream workstream, string? planPath = null, StartMode? startMode = null,
        string? forkFromSessionId = null)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        LastRefusal = null;

        if (Blocked is { } blocked)
        {
            LastRefusal = StartNotice.Refusal(workstream.Title, blocked);

            return null;
        }

        if (_claude.Locate() is not { } claudePath
            || _terminals.Resolve() is not { Source: not TerminalSource.None } terminal)
        {
            return null;
        }

        var settings = _settings.Read();
        var requested = startMode ?? settings.DefaultStartMode;

        bool fork = !string.IsNullOrWhiteSpace(forkFromSessionId);
        var mode = fork
            ? LaunchMode.FirstRun
            : StartModeChoice.For(requested,
                !string.IsNullOrWhiteSpace(workstream.LastSessionId) && TranscriptExists(_projectsDirectory, workstream.LastSessionId));
        var resume = mode == LaunchMode.Resume;
        var sessionId = resume ? workstream.LastSessionId! : _sessionIds.Create();

        var handoff = HandoffPath.For(workstream);
        var fullOpening = SessionOpening.For(
            settings.SessionPreamble,
            settings.ContinuePrompt,
            workstream,
            SessionOpening.HasHistory(workstream, File.Exists(handoff)),
            handoff,
            File.Exists(handoff),
            planPath,
            settings.IdentityPrompt);

        // A resume keeps its conversation, so it opens with one line. The full opening still
        // travels with it, for the shim to use if the resume dies at once and is reminted fresh.
        // A fork holds its parent's conversation too, so it is told only what this workstream asks
        // of every session, and whatever facts the contributors add.
        var opening = fork
            ? SessionOpening.ForFork(workstream, handoff)
            : resume
                ? SessionOpening.ForResume(workstream, _clock.UtcNow, handoff)
                : fullOpening;

        // Which window this tab joins is the whole of grouping: same name, same window; a name
        // nothing is using yet makes a new one. Nothing else has to exist for sessions to be grouped.
        var windowName = WindowGroupName.For(settings.TerminalWindowName, workstream);

        string? mcpConfig = McpConfigFor?.Invoke(sessionId);
        var request = new WorkstreamLaunchRequest(workstream, Guid.NewGuid().ToString("N"), sessionId,
            mode, claudePath, terminal.ExecutablePath, _launcherPath, _pipeName,
            windowName, opening, mcpConfig, resume ? fullOpening : null,
            fork ? forkFromSessionId : null, mcpConfig is null ? null : AllowedTools);

        var runId = Guid.NewGuid();
        LaunchSpec spec = WorkstreamLaunchPlanner.Spec(request);

        if (Composer is { } composer)
        {
            try
            {
                spec = composer.Compose(new LaunchDraft(spec, workstream, runId.ToString("N")), Contributors);
            }
            catch (InvalidOperationException exception)
            {
                TheseusLog.Warning(exception, "The launch of {Workstream} could not be composed", workstream.Key);
                LastRefusal = StartNotice.Refusal(workstream.Title, exception.Message);

                return null;
            }
        }

        var plan = WorkstreamLaunchPlanner.Plan(request, spec, DateTimeOffset.UtcNow.AddMinutes(2));
        SessionRun run = new(runId, sessionId, workstream.Key, spec.WorkingDirectory,
            null, resume ? SessionLaunchMode.Resume : SessionLaunchMode.FirstRun, workstream.Prompt,
            workstream.Title, workstream.ColorHex, DateTimeOffset.UtcNow, null, null, null, null,
            SessionExitReason.Unknown)
        {
            ForkedFromSessionId = spec.ForkFromSessionId,
        };

        // Every launch, said out loud. The run log records that one happened but not what asked for
        // it, and on 2026-09-08 one press of Restart produced two launches forty seconds apart with
        // nothing to show which caller made either. One line here turns that from a mystery into a
        // reading.
        TheseusLog.Information(
            "Launching {Workstream} as {Mode} ({Requested} asked for) into window {Window}: ticket {Ticket}, run {Run}, session {Session}",
            workstream.Key, mode, requested, windowName, plan.Ticket.Ticket, runId, sessionId);

        _ticketIssued?.Invoke(plan.Ticket.Ticket, workstream.Key, runId);
        _sink.Expect(plan.Ticket.Ticket, run);
        _pipe.Register(plan.Ticket);

        try
        {
            plan = StartWithFallback(plan, workstream.Key);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _pipe.Withdraw(plan.Ticket.Ticket);
            _sink.Forget(plan.Ticket.Ticket);
            TheseusLog.Warning(exception, "The terminal {Terminal} would not start for {Workstream}",
                plan.TerminalExecutablePath, workstream.Key);
            LastRefusal = StartNotice.Refusal(workstream.Title, exception.Message);
            _sink.TicketRefused(plan.Ticket.Ticket, $"The terminal would not start: {exception.Message}");

            return null;
        }

        _runs.Append(run);

        return sessionId;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipe.DisposeAsync();

    /// <summary>
    /// Whether a transcript exists for a session. The directory is never computed from the working
    /// directory: it is pinned to wherever the session was first created, which may no longer match.
    /// </summary>
    public static bool TranscriptExists(string projectsDirectory, string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return false;
        }

        return Directory.Exists(projectsDirectory)
               && Directory.EnumerateFiles(projectsDirectory, $"{sessionId}.jsonl", SearchOption.AllDirectories).Any();
    }

    /// <summary>
    /// Starts the terminal, and when Windows refuses the package's own executable starts the
    /// <c>wt.exe</c> alias instead with the same arguments, remembering the refusal so later launches
    /// go straight to the alias. Reported as a refusal only if the alias fails too.
    /// </summary>
    private WorkstreamLaunchPlan StartWithFallback(WorkstreamLaunchPlan plan, string workstream)
    {
        try
        {
            Start(plan);

            return plan;
        }
        catch (System.ComponentModel.Win32Exception exception)
            when (RefusedTerminals.IsPackageRefusal(exception, plan.TerminalExecutablePath) && File.Exists(TerminalResolver.AliasPath))
        {
            TheseusLog.Warning(
                "Windows refused to start {Refused} for {Workstream} ({Reason}); starting the wt.exe alias at {Alias} instead, and using it for the rest of this run",
                plan.TerminalExecutablePath, workstream, exception.Message, TerminalResolver.AliasPath);

            RefusedTerminals.Shared.Add(plan.TerminalExecutablePath);
            (_terminals as CachedTerminalResolver)?.Forget();

            var retry = plan with { TerminalExecutablePath = TerminalResolver.AliasPath };
            Start(retry);

            return retry;
        }
    }

    private static void Start(WorkstreamLaunchPlan plan)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = plan.TerminalExecutablePath,
            UseShellExecute = false,
        };

        foreach (var argument in plan.TerminalArguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var terminal = Process.Start(startInfo);

        TheseusLog.Debug("Started {Terminal} (process {Process}) with {Arguments}", plan.TerminalExecutablePath,
            terminal?.Id, string.Join(" | ", plan.TerminalArguments));
    }
}
