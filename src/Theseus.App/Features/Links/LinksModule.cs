using System.Windows;
using Theseus.App.Features.Notes;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Features;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Pack;
using Theseus.Core.Persistence;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;

namespace Theseus.App.Features.Links;

/// <summary>
/// Blocked-by links between cards: the tools a session marks its card blocked with, clearing on the
/// merge of the blocking pull request, the message that tells the blocked card, and the card badges
/// and drawer section. Always on: without an event source links still clear by hand.
/// </summary>
internal sealed class LinksModule : IFeatureModule
{
    public const int DrawerSectionOrder = 30;

    public string Name => "Links";

    public void Register(FeatureRegistry registry)
    {
        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();
        ICardDataStore data = registry.Service<ICardDataStore>();
        ISessionMailbox mailbox = registry.Service<ISessionMailbox>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        IPullRequestFeed feed = registry.Service<IPullRequestFeed>();
        bool automatic = registry.Service<PackBinding>() is PackBinding.Loaded { Manifest.EventSources.Count: > 0 };

        ICardWatchList watches = registry.Service<ICardWatchList>();
        LinkBook book = new(data, registry.Service<ICardLog>(), mailbox, registry.Service<MessageKinds>(), clock, watches, feed);
        PlanWorkstreams workstreams = new(registry.Service<IPlanStore>(), new BoardStore(paths.BoardFile), registry.Service<ISettingsStore>());
        SessionRegistryReader sessions = new(paths.SessionsDirectory, new ProcessProbe());
        ICardDirectory directory = new BoardCardDirectory(workstreams.Read, () => sessions.Read().Live);

        registry.AddService(book);
        feed.Subscribe(book.OnFactAsync);

        foreach (MessageKindInfo kind in LinkBook.Kinds)
        {
            registry.Add(kind);
        }

        foreach (IMcpTool tool in LinkTools.Create(book, directory, refresh, () => clock.UtcNow))
        {
            registry.Add(tool);
        }

        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();
        LinksSectionViewModel section = new(book, directory, refresh, automatic);

        drawer.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                section.Follow(drawer.Key);
            }
        };

        registry.Add<ResourceDictionary>(new LinksResources());
        registry.Add(new DrawerSectionRegistration("Links", DrawerSectionOrder, section));
        registry.Add<IRefreshParticipant>(new LinksParticipant(book, watches, mailbox, section, TimeZoneInfo.Local));

        TheseusLog.Information("Blocked-by links are on; they clear {How}",
            automatic ? "when the blocking pull request merges, or by hand" : "by hand only: no pack event source reports merges");
    }
}
