using Theseus.Core.Domain;
using Theseus.Core.Messaging;
using Theseus.Core.Terminal;

namespace Theseus.Core.Launching;

/// <summary>Builds the plan for one workstream launch.</summary>
public static class WorkstreamLaunchPlanner
{
    /// <summary>Turns a launch request into a registrable ticket and a terminal command.</summary>
    public static WorkstreamLaunchPlan Plan(WorkstreamLaunchRequest request, DateTimeOffset expiresUtc) =>
        Plan(request, Spec(request), expiresUtc);

    /// <summary>The launch the request describes, before anything is contributed to it.</summary>
    public static LaunchSpec Spec(WorkstreamLaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        Workstream workstream = request.Workstream;

        return new LaunchSpec(
            request.SessionId,
            request.Mode,
            request.ClaudeExecutablePath,
            workstream.WorkingDirectory,
            workstream.Title,
            request.Opening,
            workstream.AddDirectories)
        {
            McpConfig = request.McpConfig,
            AllowedTools = request.AllowedTools,
            PromptIfReminted = request.OpeningIfReminted,
            ForkFromSessionId = request.ForkFromSessionId,
        };
    }

    /// <summary>The ticket and terminal command for a launch whose specification is already composed.</summary>
    public static WorkstreamLaunchPlan Plan(WorkstreamLaunchRequest request, LaunchSpec spec, DateTimeOffset expiresUtc)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(spec);

        Workstream workstream = request.Workstream;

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
}
