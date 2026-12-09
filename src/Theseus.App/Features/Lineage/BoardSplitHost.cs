using System.Windows.Threading;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;

namespace Theseus.App.Features.Lineage;

/// <summary>
/// The split's side of the board: a fork's card is made the way the new-card form makes one, and its
/// session is started and remembered the way Start does. The board's own view models are only
/// touched on the UI thread; plan files and the run log are read and written off it.
/// </summary>
internal sealed class BoardSplitHost(
    IForkLauncher launcher,
    IPlanStore plans,
    IRunLog runs,
    BoardViewModel board,
    ShellViewModel shell,
    ITabColourAllocator colours,
    Dispatcher ui,
    ISystemClock clock) : ISplitHost
{
    public string? Impediment => launcher.Impediment;

    public async Task<Workstream> CreateCardAsync(ForkCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        string key = await Task.Run(() =>
        {
            IReadOnlyList<string> keys = plans.Keys();
            string unique = WorkstreamKey.Unique(request.Title, keys);
            IReadOnlyList<string> inUse = [.. keys
                .Select(known => plans.TryRead(known)?.Color)
                .Where(colour => !string.IsNullOrWhiteSpace(colour))
                .Select(colour => colour!)];

            plans.Write(unique, new SessionPlan(keys.Count + 1, request.Title, colours.Allocate(new ColourAllocationState(inUse, [])),
                request.Parent.WorkingDirectory, [.. request.Parent.AddDirectories], null,
                clock.UtcNow.ToLocalTime().ToString("s"), request.Role));

            return unique;
        }, cancellationToken).ConfigureAwait(false);

        return await ui.InvokeAsync(() =>
        {
            shell.Refresh();
            board.Place(key, request.Parent.Column, request.Parent.Area);

            return board.Card(key)?.Workstream
                   ?? throw new InvalidOperationException($"The card {key} was written to {plans.PathFor(key)} but is not on the board.");
        }, DispatcherPriority.Normal, cancellationToken);
    }

    public async Task<ForkStart> StartForkAsync(Workstream child, string parentSessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(child);

        if (await launcher.PrepareAsync(child, cancellationToken).ConfigureAwait(false) is { } unprepared)
        {
            return ForkStart.Refused(unprepared);
        }

        ForkLaunch launch = await ui.InvokeAsync(() =>
        {
            ForkLaunch started = launcher.LaunchFork(board.Pin(child), plans.PathFor(child.Key), parentSessionId);

            if (started.SessionId is { } sessionId)
            {
                board.RememberSession(child.Key, sessionId);
            }

            return started;
        }, DispatcherPriority.Normal, cancellationToken);

        if (launch.SessionId is not { } minted)
        {
            return ForkStart.Refused(launch.Refusal ?? $"The tab for {child.Title} could not be started.");
        }

        return await Task.Run(() =>
        {
            if (plans.TryRead(child.Key) is { } plan)
            {
                plans.Write(child.Key, plan with { ResumeSessionId = minted });
            }

            return new ForkStart(minted, RunOf(minted, child.Key)?.Id.ToString("N"), null);
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task<string?> FailureOfAsync(ForkStart start, CancellationToken cancellationToken) =>
        Task.Run(() => start.SessionId is { } sessionId
                       && runs.Read().LastOrDefault(run => run.Id.ToString("N") == start.LaunchId
                                                           || (start.LaunchId is null && run.ClaudeSessionId == sessionId)) is { HasEnded: true } ended
            ? ended.LaunchFailure is { } said
                ? $"Its launch failed: {said}"
                : $"Its launch ended before a session start was seen ({Describe(ended)}). The parent session {ended.ForkedFromSessionId} may not be resumable from {ended.WorkingDirectory}."
            : null, cancellationToken);

    private SessionRun? RunOf(string sessionId, string cardKey) =>
        runs.Read().LastOrDefault(run => string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase)
                                         && string.Equals(run.WorkstreamKey, cardKey, StringComparison.OrdinalIgnoreCase));

    private static string Describe(SessionRun run) => run.ExitReason switch
    {
        SessionExitReason.NeverStarted => "no session ever started",
        SessionExitReason.ClosedCleanly => "the session closed at once",
        _ => run.ExitCode is { } code ? $"exit code {code}" : "it crashed or was killed",
    };
}
