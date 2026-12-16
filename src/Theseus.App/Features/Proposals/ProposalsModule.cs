using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Theseus.App.Features.Inbox;
using Theseus.App.Features.Notes;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Core.Lineage;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Persistence;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;
using Theseus.Core.Settings;

namespace Theseus.App.Features.Proposals;

/// <summary>
/// A session proposes a new card for work that belongs elsewhere; the owner approves or rejects it in
/// the Inbox. An approved proposal becomes a card through the board's one card-creation path, started
/// fresh or as a lineage fork, and both cards keep the relationship: who proposed it, what done
/// means, and what was reported back.
/// </summary>
internal sealed class ProposalsModule : IFeatureModule
{
    public const int DrawerOrder = 25;

    public string Name => "Proposals";

    public void Register(FeatureRegistry registry)
    {
        TheseusPaths paths = registry.Service<TheseusPaths>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        ShellViewModel shell = registry.Service<ShellViewModel>();
        BoardViewModel board = registry.Service<BoardViewModel>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();
        PlanWorkstreams workstreams = new(registry.Service<IPlanStore>(), new BoardStore(paths.BoardFile), registry.Service<ISettingsStore>());

        ProposalStore store = new(registry.Service<ICardDataStore>(), paths.CardsRoot);
        BoardProposalHost host = new(registry.Service<ICardCreator>(), registry.Service<LinkBook>(), registry.Service<SplitService>(),
            shell, board, Dispatcher.CurrentDispatcher);
        ProposalService service = new(store, workstreams.Read, host, registry.Service<ICardLog>(), registry.Service<ISessionMailbox>(),
            registry.Service<MessageKinds>(), registry.Service<ISystemClock>(), paths.CardsRoot);

        foreach (MessageKindInfo kind in ProposalText.Kinds)
        {
            registry.Add(kind);
        }

        foreach (IMcpTool tool in ProposalTools.Create(service, refresh))
        {
            registry.Add(tool);
        }

        registry.Service<WhoAmIFacts>().Add(new ProposalWhoAmIFacts(service));

        void OpenCard(string key)
        {
            if (board.Card(key) is { } card)
            {
                shell.SelectCardCommand.Execute(card);
            }
        }

        registry.Service<InboxGuests>().Add(new ProposalInboxGuest(store, service, refresh,
            () => ([.. board.Stages], [.. board.Rows.Select(row => row.Area)]), OpenFile, OpenCard, shell.Warn));

        ProposalsSectionViewModel section = new(
            (key, cancellationToken) => Task.Run(() => ProposalsParticipant.ReadAsync(service, key, null, cancellationToken), cancellationToken),
            OpenFile, OpenCard);

        drawer.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                _ = section.ShowCardAsync(drawer.Key, CancellationToken.None);
            }
        };

        registry.Add<ResourceDictionary>(new ProposalsResources());
        registry.Add(new DrawerSectionRegistration("Proposals", DrawerOrder, section));
        registry.Add<IRefreshParticipant>(new ProposalsParticipant(service, section));
    }

    // The shell opens the file in whatever Windows has for it; that program has a window of its own and no console is made for it.
    private static void OpenFile(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, CreateNoWindow = true })?.Dispose();
}
