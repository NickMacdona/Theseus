using System.Windows;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Delivery;

/// <summary>
/// What keeps messages moving once they are enqueued: the transcripts of the board's sessions are
/// followed, a delivered message is confirmed when its token is read back, and an idle session is
/// woken for an interrupt. Also the owner's view of it: a badge for what waits, and a drawer section
/// listing what was sent to the card on show.
/// </summary>
internal sealed class DeliveryModule : IFeatureModule
{
    public const int SectionOrder = 20;

    public string Name => "Delivery";

    public void Register(FeatureRegistry registry)
    {
        ISessionMailbox mailbox = registry.Service<ISessionMailbox>();
        ITranscriptFollower follower = registry.Service<ITranscriptFollower>();
        ISystemClock clock = registry.Service<ISystemClock>();
        WakeAttempts attempts = new();

        follower.Subscribe(new DeliveryConfirmation(mailbox, () => clock.UtcNow));

        registry.Add<IRefreshParticipant>(new TranscriptPumpParticipant(follower));
        registry.Add<IRefreshParticipant>(new IdleWakeParticipant(
            mailbox, AttentionSampler.IdleFor, IdleNudge.Wake, IdleWakePolicy.DefaultUserQuiet, attempts));

        // The expired and closed records are only kept by the file mailbox, so the view needs it.
        FileSessionMailbox files = mailbox as FileSessionMailbox ?? throw new InvalidOperationException(
            $"The delivery view reads expired and closed messages from {nameof(FileSessionMailbox)}, but the mailbox service is {mailbox.GetType().FullName}.");

        DeliveryLedger ledger = new(mailbox, files.Expired, files.Closed, registry.Service<ICardDataStore>());
        DeliveryActions actions = new(mailbox, ledger, attempts, IdleNudge.Wake, () => clock.UtcNow);
        DeliverySectionViewModel section = new(actions, ledger, registry.Service<IRefreshRequests>(), () => clock.UtcNow);
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();

        drawer.PropertyChanged += async (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                await section.ShowAsync(drawer.Key);
            }
        };

        registry.Add<IRefreshParticipant>(new DeliveryViewParticipant(ledger, actions, section));
        registry.Add<ResourceDictionary>(new DeliveryResources());
        registry.Add(new DrawerSectionRegistration("Delivery", SectionOrder, section));
    }
}
