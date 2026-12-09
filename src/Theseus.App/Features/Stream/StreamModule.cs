using System.IO;
using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Refresh;
using Theseus.Core.Streams;

namespace Theseus.App.Features.Stream;

/// <summary>
/// A card is one stream of work: one branch, one worktree per repository it changes. Saving the
/// card's Stream section makes the worktrees; a launch adds them to the session; the card shows the
/// branch; clean worktrees are removed only when the owner ticks them.
/// </summary>
internal sealed class StreamModule : IFeatureModule
{
    public const int DrawerOrder = 20;

    public const int PanelOrder = 40;

    public string Name => "Stream";

    public void Register(FeatureRegistry registry)
    {
        IFeatureSettings settings = registry.Service<IFeatureSettings>();
        ICardDataStore data = registry.Service<ICardDataStore>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        StreamBook book = new();

        StreamSetup setup = StreamSetup.Decide(
            settings.Read<StreamSettings>(StreamSettings.FeatureName),
            settings.PathFor(StreamSettings.FeatureName),
            Directory.Exists,
            GitLocator.Find(Environment.GetEnvironmentVariable("PATH")));

        switch (setup)
        {
            case StreamSetup.Inert inert:
                TheseusLog.Information("Stream feature inert: {Reason}", inert.Reason);

                if (inert.TellOwner)
                {
                    registry.Add<IRefreshParticipant>(new StreamNoticeParticipant(inert.Reason, null));
                }

                return;

            case StreamSetup.Invalid invalid:
                TheseusLog.Warning("Stream feature misconfigured, cards with worktrees will not start: {Problem}", invalid.Problem);
                registry.Add<IRefreshParticipant>(new StreamNoticeParticipant(invalid.Problem,
                    async cancellationToken => book.SetStreams(await StreamService.ReadStreamsAsync(data, cancellationToken).ConfigureAwait(false))));
                registry.Add<ILaunchContributor>(new StreamLaunchContributor(invalid, book, _ => { }));
                registry.Add(new DrawerSectionRegistration("Stream", DrawerOrder, new StreamProblemViewModel(invalid.Problem)));
                registry.Add<ResourceDictionary>(new StreamResources());

                return;

            case StreamSetup.Ready ready:
                TheseusLog.Information("Stream feature on: worktrees in {Worktrees}, clones in {Clones}, git at {Git}",
                    ready.WorktreesDirectory, ready.ClonesDirectory, ready.GitExecutable);
                RegisterReady(registry, ready, data, refresh, book);

                return;

            default:
                throw new InvalidOperationException($"Unknown stream setup {setup.GetType().Name}.");
        }
    }

    private static void RegisterReady(FeatureRegistry registry, StreamSetup.Ready ready, ICardDataStore data, IRefreshRequests refresh, StreamBook book)
    {
        ISystemClock clock = registry.Service<ISystemClock>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();

        StreamService service = new(ready, new GitRunner(ready.GitExecutable), data, registry.Service<ICardLog>(), book, () => clock.UtcNow);
        service.Prepared += cardKey => refresh.Request($"worktrees of {cardKey} prepared");

        StreamFacets facets = new(book);
        OrphanWorktreesViewModel orphans = new(service, refresh);

        registry.Add<IRefreshParticipant>(new StreamBadgeParticipant(book, facets));
        registry.Add<IRefreshParticipant>(new StreamStatusParticipant(service, facets, orphans.Update));
        registry.Add<ILaunchContributor>(new StreamLaunchContributor(ready, book, service.PrepareInBackground));
        registry.Add(new DrawerSectionRegistration("Stream", DrawerOrder,
            new StreamSectionViewModel(service, drawer, () => drawer.Key, refresh)));
        registry.Add(new PanelRegistration("Worktrees", PanelOrder, orphans));
        registry.Add<ResourceDictionary>(new StreamResources());
    }
}
