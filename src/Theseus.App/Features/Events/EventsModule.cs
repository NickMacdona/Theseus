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

namespace Theseus.App.Features.Events;

/// <summary>
/// Watches pull requests through the pack's event sources and tells the sessions that care what
/// happened to them. <see cref="IPullRequestFeed"/>, <see cref="ICardWatchList"/> and
/// <see cref="CardWatchStore"/> are always registered, so a module listed later can use them whether
/// or not a pack is loaded; everything else is registered only when the loaded pack lists an event
/// source.
/// </summary>
internal sealed class EventsModule : IFeatureModule
{
    public const int PanelOrder = 40;

    public const int DrawerSectionOrder = 40;

    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(8);

    public string Name => "Events";

    public void Register(FeatureRegistry registry)
    {
        PackBinding pack = registry.Service<PackBinding>();
        ISystemClock clock = registry.Service<ISystemClock>();
        TheseusPaths paths = registry.Service<TheseusPaths>();

        PullRequestFeed feed = new(new PullRequestLedgerFile(PullRequestLedgerFile.PathIn(paths)), clock);

        ICardDataStore data = registry.Service<ICardDataStore>();
        CardWatchStore store = new(data);
        WatchBook book = new(store);
        CardWatchList watches = new(store, book,
            new WatchListBuilder(new PullRequestResolver(new GitRemoteReader()).Resolve, data, store));

        registry.AddService<IPullRequestFeed>(feed);
        registry.AddService(store);
        registry.AddService<ICardWatchList>(watches);

        if (pack is not PackBinding.Loaded { Manifest.EventSources.Count: > 0 } loaded)
        {
            TheseusLog.Information("Pull request events are off: {Reason}", pack switch
            {
                PackBinding.None => "no pack is configured",
                PackBinding.Invalid => "the configured pack is invalid",
                _ => "the loaded pack lists no event sources",
            });

            return;
        }

        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        PullRequestFactRouter router = new(book, store, registry.Service<ISessionMailbox>(),
            registry.Service<MessageKinds>(), registry.Service<ICardLog>(), clock);

        feed.Subscribe(router.RouteAsync);

        EventSourceHost host = new(loaded.Manifest.EventSources, new PackProcessRunner(), EventSourceOptions.Default,
            () => book.WatchLine, feed.AcceptAsync, clock);

        book.Changed += host.WatchChanged;
        feed.Changed += () => refresh.Request("a pull request changed");
        host.StatusChanged += () => refresh.Request("an event source changed state");

        foreach (MessageKindInfo kind in PullRequestFactRouter.Kinds)
        {
            registry.Add(kind);
        }

        foreach (IMcpTool tool in WatchPullRequestTools.Create(store, book, feed))
        {
            registry.Add(tool);
        }

        PullRequestsSectionViewModel section = new(registry.Service<DetailDrawerViewModel>());
        EventSourcesPanelViewModel panel = new();

        registry.Add<ResourceDictionary>(new EventsResources());
        registry.Add(new DrawerSectionRegistration("Pull requests", DrawerSectionOrder, section));
        registry.Add(new PanelRegistration("Events", PanelOrder, panel));
        registry.Add<IRefreshParticipant>(new PullRequestEventsParticipant(
            watches, feed, host, section, panel, TimeZoneInfo.Local));

        TheseusLog.Information("Pull request events are on: {Count} event source(s) from pack {Pack}: {Sources}",
            loaded.Manifest.EventSources.Count, loaded.Manifest.Name,
            string.Join(", ", loaded.Manifest.EventSources.Select(source => source.Name)));

        if (Application.Current is { } application)
        {
            // Off the UI thread, which is blocked here on purpose: the process is about to end, and
            // a source left running would outlive the window.
            application.Exit += (_, _) =>
            {
                if (!Task.Run(() => host.DisposeAsync().AsTask()).Wait(StopLimit))
                {
                    TheseusLog.Warning("The event sources had not stopped {Limit} after the application closed", StopLimit);
                }
            };
        }
    }
}
