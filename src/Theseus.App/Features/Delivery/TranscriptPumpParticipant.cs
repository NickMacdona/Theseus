using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Delivery;

/// <summary>
/// Follows the session of every card on the board and reads what their transcripts gained since
/// the last refresh. Every transcript observer in the application is fed from here.
/// </summary>
internal sealed class TranscriptPumpParticipant(ITranscriptFollower follower) : IRefreshParticipant
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly HashSet<string> _followed = new(StringComparer.OrdinalIgnoreCase);

    public string Name => "session transcripts";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        HashSet<string> wanted = new(
            snapshot.Cards.Select(card => card.LastSessionId).OfType<string>().Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.OrdinalIgnoreCase);

        foreach (string gone in _followed.Except(wanted, StringComparer.OrdinalIgnoreCase).ToList())
        {
            follower.Unfollow(gone);
            _followed.Remove(gone);
        }

        foreach (string added in wanted.Except(_followed, StringComparer.OrdinalIgnoreCase).ToList())
        {
            follower.Follow(added);
            _followed.Add(added);
        }

        try
        {
            await follower.PumpAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TranscriptObserverException exception)
        {
            // The pass itself completed and the offsets moved on, so the lines these observers
            // missed are not read again: the user is told which observer lost them.
            string failed = string.Join("; ", exception.Failures
                .Select(failure => $"{failure.Observer.GetType().Name}: {failure.Exception.Message}")
                .Distinct());

            return surface => surface.Notice($"Some transcript lines were not processed. {failed}");
        }

        return _ => { };
    }
}
