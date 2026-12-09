using Theseus.App.Services;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;

namespace Theseus.App.Features.Lineage;

/// <summary>Starts a fork through the same coordinator every other launch goes through.</summary>
internal sealed class CoordinatorForkLauncher(LaunchCoordinator launcher) : IForkLauncher
{
    public string? Impediment => launcher.Impediment;

    public Task<string?> PrepareAsync(Workstream card, CancellationToken cancellationToken) =>
        launcher.PrepareAsync(card, cancellationToken);

    public ForkLaunch LaunchFork(Workstream card, string? planPath, string parentSessionId)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentException.ThrowIfNullOrWhiteSpace(parentSessionId);

        return launcher.Launch(card, planPath, startMode: null, forkFromSessionId: parentSessionId) is { } sessionId
            ? new ForkLaunch(sessionId, null)
            : new ForkLaunch(null, launcher.LastRefusal ?? launcher.Impediment ?? $"The tab for {card.Title} could not be started.");
    }
}
