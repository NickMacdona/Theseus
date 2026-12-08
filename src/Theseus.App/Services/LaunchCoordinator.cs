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
    private readonly ILaunchEventSink _sink;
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
        _sink = sink;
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

        _pipe = new LaunchPipeServer(pipeName, sink, clock);
        _pipe.Start();
    }

    /// <summary>Whether everything a launch needs was found on this machine.</summary>
    public bool CanLaunch => _claude.Locate() is not null
                             && _terminals.Resolve().Source != TerminalSource.None
                             && File.Exists(_launcherPath);

    /// <summary>Why a launch is impossible, when it is.</summary>
    public string? Impediment
    {
        get
        {
            if (_claude.Locate() is null)
            {
                return "Claude Code could not be found. Set its path in settings.";
            }

            if (_terminals.Resolve().Source == TerminalSource.None)
            {
                return "Windows Terminal could not be found.";
            }

            return File.Exists(_launcherPath)
                ? null
                : $"The launcher shim is missing from {_launcherPath}.";
        }
    }

    /// <summary>
    /// Makes the <c>--mcp-config</c> value for a session, once the session time server is listening.
    /// Null means it is not, and sessions start without it rather than pointed at nothing.
    /// </summary>
    public Func<string, string?>? McpConfigFor { get; set; }

    /// <summary>Why the last <see cref="Launch"/> failed to open its tab, when the terminal refused it.</summary>
    public string? LastRefusal { get; private set; }

    /// <summary>Opens a tab for one workstream and records the attempt.</summary>
    /// <returns>The session identifier the tab was started under, or null if it could not start.</returns>
    /// <param name="startMode">
    /// Resume the last conversation or start fresh from the handoff. Null means the board's default.
    /// </param>
    public string? Launch(Workstream workstream, string? planPath = null, StartMode? startMode = null)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        LastRefusal = null;

        if (_claude.Locate() is not { } claudePath
            || _terminals.Resolve() is not { Source: not TerminalSource.None } terminal)
        {
            return null;
        }

        var settings = _settings.Read();
        var requested = startMode ?? settings.DefaultStartMode;

        var mode = StartModeChoice.For(requested,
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
        var opening = resume
            ? SessionOpening.ForResume(workstream, _clock.UtcNow, handoff)
            : fullOpening;

        // Which window this tab joins is the whole of grouping: same name, same window; a name
        // nothing is using yet makes a new one. Nothing else has to exist for sessions to be grouped.
        var windowName = WindowGroupName.For(settings.TerminalWindowName, workstream);

        var request = new WorkstreamLaunchRequest(workstream, Guid.NewGuid().ToString("N"), sessionId,
            mode, claudePath, terminal.ExecutablePath, _launcherPath, _pipeName,
            windowName, opening, McpConfigFor?.Invoke(sessionId), resume ? fullOpening : null);

        var plan = WorkstreamLaunchPlanner.Plan(request, DateTimeOffset.UtcNow.AddMinutes(2));

        var runId = Guid.NewGuid();

        // Every launch, said out loud. The run log records that one happened but not what asked for
        // it, and on 2026-09-08 one press of Restart produced two launches forty seconds apart with
        // nothing to show which caller made either. One line here turns that from a mystery into a
        // reading.
        TheseusLog.Information(
            "Launching {Workstream} as {Mode} ({Requested} asked for) into window {Window}: ticket {Ticket}, run {Run}, session {Session}",
            workstream.Key, mode, requested, windowName, plan.Ticket.Ticket, runId, sessionId);

        _ticketIssued?.Invoke(plan.Ticket.Ticket, workstream.Key, runId);
        _pipe.Register(plan.Ticket);

        try
        {
            plan = StartWithFallback(plan, workstream.Key);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _pipe.Withdraw(plan.Ticket.Ticket);
            TheseusLog.Warning(exception, "The terminal {Terminal} would not start for {Workstream}",
                plan.TerminalExecutablePath, workstream.Key);
            LastRefusal = StartNotice.Refusal(workstream.Title, exception.Message);
            _sink.TicketRefused(plan.Ticket.Ticket, $"The terminal would not start: {exception.Message}");

            return null;
        }

        _runs.Append(new SessionRun(runId, sessionId, workstream.Key, workstream.WorkingDirectory,
            null, resume ? SessionLaunchMode.Resume : SessionLaunchMode.FirstRun, workstream.Prompt,
            workstream.Title, workstream.ColorHex, DateTimeOffset.UtcNow, null, null, null, null,
            SessionExitReason.Unknown));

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
