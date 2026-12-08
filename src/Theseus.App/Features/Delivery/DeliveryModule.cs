using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Delivery;

/// <summary>
/// What keeps messages moving once they are enqueued: the transcripts of the board's sessions are
/// followed, a delivered message is confirmed when its token is read back, and an idle session is
/// woken for an interrupt.
/// </summary>
internal sealed class DeliveryModule : IFeatureModule
{
    public string Name => "Delivery";

    public void Register(FeatureRegistry registry)
    {
        ISessionMailbox mailbox = registry.Service<ISessionMailbox>();
        ITranscriptFollower follower = registry.Service<ITranscriptFollower>();
        ISystemClock clock = registry.Service<ISystemClock>();

        follower.Subscribe(new DeliveryConfirmation(mailbox, () => clock.UtcNow));

        registry.Add<IRefreshParticipant>(new TranscriptPumpParticipant(follower));
        registry.Add<IRefreshParticipant>(new IdleWakeParticipant(
            mailbox, AttentionSampler.IdleFor, IdleNudge.Wake, IdleWakePolicy.DefaultUserQuiet));
    }
}
