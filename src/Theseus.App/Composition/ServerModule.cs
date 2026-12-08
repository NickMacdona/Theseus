using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Locks;
using Theseus.Model.Persistence;
using Theseus.Model.Settings;

namespace Theseus.App.Composition;

/// <summary>
/// The local MCP and lock server sessions talk to: the handler behind every tool, and the HTTP server that serves it
/// and the lock script. Sessions say what they are working on here; the time comes from the sampler.
/// </summary>
public sealed class ServerModule(StartupState startup, TimeModule time)
{
    /// <summary>Registers the server's objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(Handler);
        services.AddSingleton(provider => new McpHttpServer(
            provider.GetRequiredService<Theseus.Model.Mcp.McpHandler>(),
            Theseus.Model.Sessions.TheseusMcp.DefaultPort,
            new Theseus.Model.Mcp.LocalRequestGate(),
            new LockHttpApi(provider.GetRequiredService<LockBook>(), () => DateTimeOffset.UtcNow)));
    }

    /// <summary>
    /// What the handler learns once the shell and launcher exist: whether a session runs unattended, the piece events,
    /// and where a proposal in a project is written.
    /// </summary>
    public void WireHandler(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        SettingsStore settings = services.GetRequiredService<SettingsStore>();
        RunLog runs = services.GetRequiredService<RunLog>();
        BoardSnapshotSource snapshots = services.GetRequiredService<BoardSnapshotSource>();
        Theseus.Model.Mcp.McpHandler mcpHandler = services.GetRequiredService<Theseus.Model.Mcp.McpHandler>();

        // From the owner's setting only (2.4 W2): the card a session runs for, and that card's project, as the board has them.
        mcpHandler.IsUnattended = sessionId => startup.Launcher?.LaunchedUnattended(sessionId) == true || runs.Read()
            .Where(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(run => run.StartedUtc)
            .Select(run => snapshots.Current.Card(run.WorkstreamKey)?.Workstream.Project)
            .FirstOrDefault() is { } project
            && Theseus.Model.Projects.UnattendedProjects.IsOn(project, settings.Read().UnattendedProjects);

        mcpHandler.PieceEvents = services.GetRequiredService<Theseus.Model.Projects.PieceEvents>();

        mcpHandler.ProposalProjectOf = project => shell.ProjectReadingOf(project)?.Folder is { } home
            ? new Theseus.Model.Proposals.ProposalProject(Path.Combine(home, "work"),
                Theseus.Model.Projects.ProjectBranchRules.GrantedPrimary(project, settings.Read().ProjectBranchRules,
                    name => shell.ProjectReadingOf(name)?.File?.PrimaryBranch))
            : null;
    }

    /// <summary>
    /// Starts the server; once it listens, tabs are given its address, the hook that tells them Theseus has stopped,
    /// and the status file is written.
    /// </summary>
    public void Serve(IServiceProvider services)
    {
        McpHttpServer server = services.GetRequiredService<McpHttpServer>();
        startup.Mcp = server;

        if (server.Start() && startup.Launcher is { } launcher)
        {
            int port = server.Port;
            launcher.McpConfigFor = sessionId => Theseus.Model.Sessions.TheseusMcp.ConfigJson(port, sessionId);

            // Sessions learn from a file, not an event, that Theseus has stopped or restarted: once it
            // has gone it can tell them nothing.
            string hook = Path.Combine(AppContext.BaseDirectory, "Theseus.Hook.exe");
            launcher.SessionSettings = File.Exists(hook) ? Theseus.Model.Status.TheseusHookSettings.Json(hook) : null;
            launcher.UnattendedSessionSettings = File.Exists(hook) ? Theseus.Model.Status.TheseusHookSettings.Json(hook, unattended: true) : null;
            launcher.Launched = sessionId => new Theseus.Model.Status.StatusSeenStore().Write(sessionId,
                Theseus.Model.Status.TheseusStatusNotice.Marker(Theseus.Model.Status.TheseusStatusFile.Read(),
                    Theseus.Model.Status.TheseusStatusFile.IsRunning));
            Theseus.Model.Status.TheseusStatusFile.Write(new Theseus.Model.Status.TheseusStatus(
                Environment.ProcessId, DateTimeOffset.UtcNow, null, AppVersion.Current));
        }
    }

    /// <summary>
    /// The handler behind every tool. The session a request belongs to is found in the run log, off the UI thread, so a
    /// busy board never keeps a session waiting on a tool call.
    /// </summary>
    private Theseus.Model.Mcp.McpHandler Handler(IServiceProvider provider)
    {
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        SettingsStore settings = provider.GetRequiredService<SettingsStore>();
        RunLog runs = provider.GetRequiredService<RunLog>();
        BoardSnapshotSource snapshots = provider.GetRequiredService<BoardSnapshotSource>();
        Theseus.Model.Projects.StageReportBook stageReports = provider.GetRequiredService<Theseus.Model.Projects.StageReportBook>();
        System.Windows.Threading.Dispatcher dispatcher = startup.Dispatcher;
        Theseus.Model.Launching.ScratchFolders scratch = new Theseus.Model.Launching.ScratchFolders(
            Path.TrimEndingDirectorySeparator(startup.DataDirectory) + Theseus.Model.Launching.ScratchFolders.Suffix);
        Theseus.Model.Worktrees.GitProcess git = new Theseus.Model.Worktrees.GitProcess();
        Theseus.Infrastructure.Platform.Git.ScratchWorktree scratchWorktrees = new Theseus.Infrastructure.Platform.Git.ScratchWorktree(git, scratch);

        if (startup.Launcher is { } launcher)
        {
            launcher.ScratchFolder = scratch.Folder;
        }

        StepChecks checks = new StepChecks(key => snapshots.Current.Card(key)?.Workstream is { } builder ? shell.CheckStepOf(builder) : null,
            shell.ChecksHoldOf, shell.HoldoutFolderOf, shell.CheckRecords, shell.CheckCards,
            key => snapshots.Current.Card(key)?.Workstream is { } builder ? scratchWorktrees.SourceOf(builder) : null,
            scratchWorktrees, shell, new DispatcherWindowThread(dispatcher), shell.Refreshes);
        shell.StalledChecks = new StalledChecks(key => _ = checks.Asked(key, onlyIfNeverChecked: false), shell.ChecksHoldOf,
            key => snapshots.Current.Card(key)?.Workstream is { } builder ? shell.CheckStepOf(builder) : null, shell.CheckRecords,
            shell.Board.Card, shell, shell.Refresh);
        Theseus.Infrastructure.Platform.Git.ScratchWorktree insideTheDataFolder = new Theseus.Infrastructure.Platform.Git.ScratchWorktree(git,
            new Theseus.Model.Launching.ScratchFolders(Path.Combine(startup.DataDirectory, "scratch")));
        startup.WhenInteractive.Add(() => _ = checks.RemoveEndedScratch(insideTheDataFolder));
        Theseus.Model.Mcp.CheckTools checkTools = new Theseus.Model.Mcp.CheckTools(key => snapshots.Current.Card(key)?.Workstream,
            key => snapshots.Current.Card(key)?.Workstream is { } builder ? shell.CheckStepOf(builder) : null, shell.CheckRecords.Of,
            () => DateTimeOffset.UtcNow);
        checkTools.PassFinished += key =>
        {
            _ = checks.PassFinished(key);
            dispatcher.BeginInvoke(() => shell.Reports?.ChecksPassed(key));
        };

        Theseus.Model.Mcp.McpSession? LaunchedSession(string sessionId) => runs.Read()
            .Where(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(run => run.StartedUtc)
            .Select(run => new Theseus.Model.Mcp.McpSession(run.ClaudeSessionId, run.WorkstreamKey, run.TabTitle))
            .FirstOrDefault();

        return new Theseus.Model.Mcp.McpHandler(
                provider.GetRequiredService<Theseus.Model.Attention.WorkLog>(),
                () => time.Measured(provider),
                LaunchedSession,
                () => DateTimeOffset.UtcNow,
                locks: provider.GetRequiredService<LockBook>(),
                links: provider.GetRequiredService<LinkBook>(),
                board: () => snapshots.Current,
                paths: new SessionPathRule(startup.Current.PlanDirectory, startup.DataDirectory),
                proposals: provider.GetRequiredService<Theseus.Model.Proposals.ProposalBook>(),
                briefFolderName: () => settings.Read().BriefFolderName,
                approve: (proposal, startNow) => dispatcher.Invoke(() => shell.ApproveFromSession(proposal, startNow)),
                workItems: provider.GetRequiredService<WorkItemBook>(),
                control: new DispatchedWorkstreamControl(shell.WorkstreamControl, dispatcher),
                gates: new DiagramCheckedSpecGates(new DispatchedSpecGates(shell.SpecGatesOnBoard, dispatcher),
                    key => SpecTextOf(shell, dispatcher, key), provider.GetRequiredService<Theseus.Model.Markdown.DiagramCheck>()),
                // Read off the UI thread: the log has its own lock, and a board busy with a dialog must not lose what it marks
                // read (review of PR 6, finding 2).
                events: shell.EventsFor,
                projectTools: new Theseus.Model.Mcp.ProjectTools(shell.MemberOf, shell.ProjectReadingOf, stageReports,
                    () => DateTimeOffset.UtcNow, zone: null, write: (project, edit) => dispatcher.Invoke(() => shell.WriteProjectFile(project, edit)),
                    pieceEvents: provider.GetRequiredService<Theseus.Model.Projects.PieceEvents>())
                {
                    ChecksAsked = key => checks.Asked(key, onlyIfNeverChecked: false),
                },
                create: (proposal, startNow) => dispatcher.Invoke(() => shell.CreateForSession(proposal, startNow)),
                askOwner: new Theseus.Model.Mcp.AskOwnerTool(shell.Questions, () => DateTimeOffset.UtcNow,
                    () => dispatcher.BeginInvoke(shell.RefreshInBackground)),
                startRequests: shell.StartRequests,
                duties: new Theseus.Model.Mcp.DutyTools(provider.GetRequiredService<Theseus.Model.Duties.DutyBook>(), record: (card, text) =>
                    dispatcher.BeginInvoke(() => shell.RecordDutyEvent(card, text))),
                arbiter: () => settings.Read().LockArbiterCard)
        {
            CheckTools = checkTools,
            ChecksSummaryOf = shell.ChecksSummaryOf,
            DiagramFaultsOf = path => FaultsInFileAsync(provider.GetRequiredService<Theseus.Model.Markdown.DiagramCheck>(), path),
            Reported = key =>
            {
                checks.Asked(key, onlyIfNeverChecked: true);
                dispatcher.BeginInvoke(() => shell.Reports?.Reported(key));
            },
        };
    }

    private static async Task<IReadOnlyList<Theseus.Model.Markdown.DiagramFault>> FaultsInFileAsync(Theseus.Model.Markdown.DiagramCheck check,
        string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        string text = await File.ReadAllTextAsync(path).ConfigureAwait(false);

        return await check.FaultsInAsync(text, CancellationToken.None).ConfigureAwait(false);
    }

    // Read on the board's thread, as gates() itself is; a board that does not answer in time leaves the spec unchecked.
    private static string? SpecTextOf(ShellViewModel shell, System.Windows.Threading.Dispatcher dispatcher, string callerKey)
    {
        System.Windows.Threading.DispatcherOperation<string?> read = dispatcher.InvokeAsync(() =>
            shell.Board.Card(callerKey) is { Workstream: { Project: { } project, Slug: { } slug } }
            && shell.ProjectReadingOf(project) is { } reading
                ? Theseus.Model.Projects.SpecGates.SpecOf(reading, slug)?.Text
                : null);

        return read.Wait(DispatchedWorkstreamControl.Wait) == System.Windows.Threading.DispatcherOperationStatus.Completed ? read.Result : null;
    }
}
