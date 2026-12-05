using Theseus.Model.Domain;
using Theseus.Model.Messaging;
using Theseus.Model.Terminal;

namespace Theseus.Model.Launching;

/// <summary>Builds the plan for one workstream launch.</summary>
public static class WorkstreamLaunchPlanner
{
    /// <summary>Turns a launch request into a registrable ticket and a terminal command.</summary>
    public static WorkstreamLaunchPlan Plan(WorkstreamLaunchRequest request, DateTimeOffset expiresUtc)
    {
        ArgumentNullException.ThrowIfNull(request);

        Workstream workstream = request.Workstream;

        LaunchSpec spec = new LaunchSpec(
            request.SessionId,
            request.Mode,
            request.ClaudeExecutablePath,
            workstream.WorkingDirectory,
            workstream.Title,
            request.Opening,
            workstream.AddDirectories)
        {
            McpConfig = request.McpConfig,
            Settings = request.Settings,
            PromptIfReminted = request.OpeningIfReminted,
            Environment = EnvironmentOf(workstream, request.ScratchFolder),
        };

        TerminalTabRequest tab = new TerminalTabRequest(
            request.TerminalWindowName,
            workstream.Title,
            workstream.ColorHex,
            workstream.WorkingDirectory,
            request.LauncherPath,
            ["--pipe", request.PipeName, "--ticket", request.Ticket]);

        return new WorkstreamLaunchPlan(
            new LaunchTicket(request.Ticket, workstream.Key, spec, expiresUtc),
            request.TerminalExecutablePath,
            WtCommandBuilder.Build(tab));
    }

    // A Tests card also gets its step's scratch worktree, which Theseus makes before it starts.
    private static Dictionary<string, string> EnvironmentOf(Workstream workstream, string? scratchFolder)
    {
        Dictionary<string, string> environment = new Dictionary<string, string>(RoleEnvironment.For(workstream.Role))
        {
            [SessionEnvironment.CardVariable] = workstream.Key,
        };

        if (workstream is { Role: WorkstreamRole.Tester, ChecksFor: { } builder } && scratchFolder is not null)
        {
            environment[ScratchFolders.Variable] = new ScratchFolders(scratchFolder).For(builder);
        }

        return environment;
    }
}
