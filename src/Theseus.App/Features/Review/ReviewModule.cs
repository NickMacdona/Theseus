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
using Theseus.Core.Streams;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Review;

/// <summary>
/// Review on the cards, in two parts that are each on or off at startup. Host threads: with a pack
/// that has an event source, the threads its sources report are kept, the owner's new comments and
/// resolutions are delivered into the watching cards' sessions as facts, and they show on the card
/// and in the drawer. Board threads: where the stream feature is set up (git found, its folders
/// set), the owner can read a card's changes in a window, make threads on picked lines and open
/// them in the card's session. With neither, nothing is registered.
/// </summary>
internal sealed class ReviewModule : IFeatureModule
{
    public const int DrawerSectionOrder = 45;

    public string Name => "Review";

    public void Register(FeatureRegistry registry)
    {
        PackBinding pack = registry.Service<PackBinding>();
        IFeatureSettings featureSettings = registry.Service<IFeatureSettings>();
        bool host = pack is PackBinding.Loaded { Manifest.EventSources.Count: > 0 };
        StreamSetup.Ready? git = StreamSetup.Decide(
            featureSettings.Read<StreamSettings>(StreamSettings.FeatureName),
            featureSettings.PathFor(StreamSettings.FeatureName),
            Directory.Exists,
            GitLocator.Find(Environment.GetEnvironmentVariable("PATH"))) as StreamSetup.Ready;

        if (!host)
        {
            TheseusLog.Information("Review threads from a pull request host are off: {Reason}", pack switch
            {
                PackBinding.None => "no pack is configured",
                PackBinding.Invalid => "the configured pack is invalid",
                _ => "the loaded pack lists no event sources",
            });
        }

        if (git is null)
        {
            TheseusLog.Information("Review of a card's changes on the board is off: the stream feature is not set up, and it supplies git and the trunk names");
        }

        if (!host && git is null)
        {
            return;
        }

        ReviewSettings settings = featureSettings.Read<ReviewSettings>(ReviewSettings.FeatureName);
        ReviewDeliverFrom deliverFrom = settings.Validate(featureSettings.PathFor(ReviewSettings.FeatureName));

        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();
        ICardDataStore data = registry.Service<ICardDataStore>();
        ISessionMailbox mailbox = registry.Service<ISessionMailbox>();
        MessageKinds kinds = registry.Service<MessageKinds>();
        ICardLog log = registry.Service<ICardLog>();
        ITranscriptFollower transcripts = registry.Service<ITranscriptFollower>();
        IPullRequestFeed feed = registry.Service<IPullRequestFeed>();
        ICardWatchList watches = registry.Service<ICardWatchList>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();

        ReviewCardLedger? ledger = null;
        ReviewService? service = null;
        BoardReviewService? board = null;

        if (host)
        {
            SessionIndex sessions = registry.Service<SessionIndex>();

            ledger = new ReviewCardLedger(data, session => sessions.Find(session)?.CardKey, () => clock.UtcNow,
                settings.EchoWindow, settings.EchoMaxFingerprints);
        }

        if (git is not null)
        {
            DiffReader diffs = new(new GitRunner(git.GitExecutable), data, git.TrunkNames, settings.DiffLimits);

            board = new BoardReviewService(new BoardThreadStore(data), diffs, mailbox, kinds, log, clock, paths.CardsRoot,
                new BoardMirroring(pack, new PackActionRunner(), watches, feed, ledger));
            board.Changed += () => refresh.Request("a board review thread changed");
            registry.Add(ModuleStop.Of("Board review", board));
        }

        foreach (MessageKindInfo kind in ReviewService.Kinds)
        {
            registry.Add(kind);
        }

        ReviewThreadStore? store = null;

        if (host && ledger is not null)
        {
            store = new ReviewThreadStore(ReviewThreadStore.FolderIn(paths.DataDirectory));
            service = new ReviewService(store, ledger, mailbox, kinds, log, clock, paths.CardsRoot, deliverFrom, settings.ClosedRetention,
                feed.FindAsync, board is null ? null : board.WasMirrored);

            transcripts.Subscribe(ledger);
            feed.SubscribeThreads(service.AcceptAsync);
            service.Changed += () => refresh.Request("a review thread changed");
            registry.Add<IMcpTool>(new ReviewThreadsTool(service, card => ReviewQueue.Of(mailbox, card, clock.UtcNow)));
        }

        BoardReviewPresenter? presenter = null;
        BoardReviewSectionViewModel? boardSection = null;

        if (board is not null)
        {
            foreach (IMcpTool tool in BoardReviewTools.Create(board, card => BoardQueue.Of(mailbox, card, clock.UtcNow)))
            {
                registry.Add(tool);
            }

            BoardReviewPresenter? made = null;
            DiffWindows windows = new(card => new DiffReviewViewModel(board, card, key => BoardQueue.Of(mailbox, key, clock.UtcNow),
                () => made?.Host(card.Key), () => clock.UtcNow, settings.DiffTrunkStale, TimeZoneInfo.Local));

            boardSection = new BoardReviewSectionViewModel(drawer,
                key =>
                {
                    if (made?.Card(key) is { } card)
                    {
                        windows.Show(card);
                    }
                },
                (key, token) => SendAllAsync(board, key, token),
                () => refresh.Request("another card is on show in the drawer"));
            made = new BoardReviewPresenter(board, mailbox, boardSection, windows, () => drawer.Key, TimeZoneInfo.Local);
            presenter = made;
            registry.Add<ResourceDictionary>(new DiffResources());
        }

        ReviewSectionViewModel section = new(drawer, (card, url, thread, token) =>
            service is null ? Task.FromResult("Pull request threads are not read on this board.") : SendAsync(service, card, url, thread, token))
        {
            Board = boardSection,
        };

        registry.Add<ResourceDictionary>(new ReviewResources());
        registry.Add(new DrawerSectionRegistration("Review", DrawerSectionOrder, section));

        if (service is not null && ledger is not null && store is not null)
        {
            registry.Add<IRefreshParticipant>(new ReviewParticipant(watches, feed, service, transcripts, ledger, mailbox, section, TimeZoneInfo.Local, presenter));
            TheseusLog.Information("Review threads are on: comments from {DeliverFrom} are delivered; threads kept in {Folder}",
                settings.DeliverFrom, Path.GetFullPath(store.Folder));
        }
        else if (presenter is not null)
        {
            registry.Add<IRefreshParticipant>(new BoardReviewParticipant(presenter));
        }

        if (git is not null)
        {
            TheseusLog.Information("Review of a card's changes is on: git at {Git}, trunk names {Trunks}, files over {MaxBytes} bytes not expanded, {MaxLines} diff lines shown per file",
                git.GitExecutable, string.Join(", ", git.TrunkNames), settings.DiffMaxFileBytes, settings.DiffMaxRenderedLines);
        }
    }

    private static async Task<string> SendAsync(ReviewService service, string card, string url, int thread, CancellationToken cancellationToken)
    {
        SessionMessage? message = await service.SendThreadAsync(card, url, thread, cancellationToken).ConfigureAwait(false);

        return message is null
            ? $"Thread {thread} is no longer held by the board."
            : $"Sent thread {thread} to this card's session as message {message.Id}.";
    }

    private static async Task<string> SendAllAsync(BoardReviewService board, string card, CancellationToken cancellationToken)
    {
        SessionMessage? message = await board.SendAllAsync(card, cancellationToken).ConfigureAwait(false);

        return message is null
            ? "Nothing to send: every comment was sent before."
            : $"Sent to this card's session as message {message.Id}.";
    }
}
