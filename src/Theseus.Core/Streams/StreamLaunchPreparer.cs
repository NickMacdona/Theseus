using Theseus.Core.Domain;
using Theseus.Core.Launching;

namespace Theseus.Core.Streams;

/// <summary>
/// Makes a card's missing worktrees before it is launched, so one press of Start is enough. A
/// worktree that cannot be made ready (it is on another branch, its fetch failed) refuses the launch
/// with what git said.
/// </summary>
public sealed class StreamLaunchPreparer(StreamService service) : ILaunchPreparer
{
    public string Name => "stream worktrees";

    public async Task<LaunchPreparation> PrepareAsync(Workstream workstream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        if (!service.Book.Loaded)
        {
            await service.LoadStreamsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (service.Book.Stream(workstream.Key) is not { Repos.Count: > 0 } stream)
        {
            return LaunchPreparation.Ready;
        }

        PrepareOutcome outcome;

        try
        {
            outcome = await service.PrepareAsync(workstream.Key, cancellationToken).ConfigureAwait(false);
        }
        catch (StreamRefusedException exception)
        {
            return LaunchPreparation.Refused(exception.Message);
        }

        return outcome.Succeeded
            ? LaunchPreparation.Ready
            : LaunchPreparation.Refused(
                $"The worktrees of {workstream.Key} on {stream.Branch} are not ready: {string.Join(" ", outcome.Problems)}");
    }
}
