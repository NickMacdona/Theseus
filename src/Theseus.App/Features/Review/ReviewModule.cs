using System.IO;
using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Review;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Review;

/// <summary>
/// Review threads on the cards: keeps the threads the pack's event sources report, delivers the
/// owner's new comments and resolutions into the watching cards' sessions as facts, and shows them
/// on the card and in the drawer. With no event source nothing is registered.
/// </summary>
internal sealed class ReviewModule : IFeatureModule
{
    public const int DrawerSectionOrder = 45;

    public string Name => "Review";

    public void Register(FeatureRegistry registry)
    {
        PackBinding pack = registry.Service<PackBinding>();

        if (pack is not PackBinding.Loaded { Manifest.EventSources.Count: > 0 })
        {
            TheseusLog.Information("Review threads are off: {Reason}", pack switch
            {
                PackBinding.None => "no pack is configured",
                PackBinding.Invalid => "the configured pack is invalid",
                _ => "the loaded pack lists no event sources",
            });

            return;
        }

        IFeatureSettings featureSettings = registry.Service<IFeatureSettings>();
        ReviewSettings settings = featureSettings.Read<ReviewSettings>(ReviewSettings.FeatureName);
        ReviewDeliverFrom deliverFrom = settings.Validate(featureSettings.PathFor(ReviewSettings.FeatureName));

        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();
        ICardDataStore data = registry.Service<ICardDataStore>();
        ISessionMailbox mailbox = registry.Service<ISessionMailbox>();
        SessionIndex sessions = registry.Service<SessionIndex>();
        ITranscriptFollower transcripts = registry.Service<ITranscriptFollower>();
        IPullRequestFeed feed = registry.Service<IPullRequestFeed>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();

        ReviewThreadStore store = new(ReviewThreadStore.FolderIn(paths.DataDirectory));
        ReviewCardLedger ledger = new(data, session => sessions.Find(session)?.CardKey, () => clock.UtcNow,
            settings.EchoWindow, settings.EchoMaxFingerprints);
        ReviewService service = new(store, ledger, mailbox, registry.Service<MessageKinds>(), registry.Service<ICardLog>(),
            clock, paths.CardsRoot, deliverFrom, settings.ClosedRetention);

        transcripts.Subscribe(ledger);
        feed.SubscribeThreads(service.AcceptAsync);
        service.Changed += () => refresh.Request("a review thread changed");

        foreach (MessageKindInfo kind in ReviewService.Kinds)
        {
            registry.Add(kind);
        }

        registry.Add<IMcpTool>(new ReviewThreadsTool(service, card => ReviewParticipant.Pending(mailbox, card)));

        ReviewSectionViewModel section = new(registry.Service<DetailDrawerViewModel>(), (card, url, thread, token) =>
            SendAsync(service, card, url, thread, token));

        registry.Add<ResourceDictionary>(new ReviewResources());
        registry.Add(new DrawerSectionRegistration("Review", DrawerSectionOrder, section));
        registry.Add<IRefreshParticipant>(new ReviewParticipant(
            new ReviewWatchers(new PullRequestResolver(new GitRemoteReader()).Resolve, data),
            feed, service, transcripts, ledger, mailbox, section, TimeZoneInfo.Local));

        TheseusLog.Information("Review threads are on: comments from {DeliverFrom} are delivered; threads kept in {Folder}",
            settings.DeliverFrom, Path.GetFullPath(store.Folder));
    }

    private static async Task<string> SendAsync(ReviewService service, string card, string url, int thread, CancellationToken cancellationToken)
    {
        SessionMessage? message = await service.SendThreadAsync(card, url, thread, cancellationToken).ConfigureAwait(false);

        return message is null
            ? $"Thread {thread} is no longer held by the board."
            : $"Sent thread {thread} to this card's session as message {message.Id}.";
    }
}
