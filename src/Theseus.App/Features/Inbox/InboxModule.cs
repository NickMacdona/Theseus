using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Inbox;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Inbox;

/// <summary>
/// One place for everything sessions wait on the owner for: questions and human-only steps from the
/// session tools, answered or dropped once on the board, with the answer delivered to the asking card.
/// </summary>
internal sealed class InboxModule : IFeatureModule
{
    public const int PanelOrder = 20;

    public const int DrawerOrder = 20;

    public string Name => "Inbox";

    public static string PanelTitle(int open) => open == 0 ? "Inbox" : $"Inbox ({open})";

    public void Register(FeatureRegistry registry)
    {
        TheseusPaths paths = registry.Service<TheseusPaths>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        ShellViewModel shell = registry.Service<ShellViewModel>();
        BoardViewModel board = registry.Service<BoardViewModel>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();

        CardInbox inbox = new(registry.Service<ICardDataStore>());
        InboxService service = new(inbox, registry.Service<ICardLog>(), registry.Service<ISessionMailbox>(),
            registry.Service<MessageKinds>(), registry.Service<ISystemClock>(), paths.CardsRoot);

        foreach (MessageKindInfo kind in InboxMessages.Kinds)
        {
            registry.Add(kind);
        }

        foreach (IMcpTool tool in InboxTools.Create(service))
        {
            registry.Add(tool);
        }

        InboxPanelViewModel panel = new(service, refresh, key =>
        {
            if (board.Card(key) is { } card)
            {
                shell.SelectCardCommand.Execute(card);
            }
        });
        InboxDrawerSectionViewModel section = new(inbox);
        InboxGuests guests = new(panel);

        registry.AddService(guests);

        drawer.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                _ = section.ShowCardAsync(drawer.Key, CancellationToken.None);
            }
        };

        registry.Add<ResourceDictionary>(new InboxResources());
        ChangingTitle title = new(PanelTitle(panel.OpenCount));

        panel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(InboxPanelViewModel.OpenCount))
            {
                title.Text = PanelTitle(panel.OpenCount);
            }
        };

        PanelRegistration tab = new(title, PanelOrder, panel) { Wide = true };
        registry.Add(tab);
        registry.Add(new DrawerSectionRegistration("Inbox", DrawerOrder, section));

        IFeatureSettings featureSettings = registry.Service<IFeatureSettings>();
        InboxSettings settings = featureSettings.Read<InboxSettings>(InboxSettings.FeatureName);
        ISystemClock clock = registry.Service<ISystemClock>();
        InboxAttention attention = new(shell, registry.Service<IOwnerDesktop>(), tab, panel);
        ITrayNotifier? notifier = null;

        if (settings.Notifications)
        {
            notifier = attention.StartNotifier();
            registry.Add(ModuleStop.Of("The Inbox notification icon", notifier));
        }

        shell.WaitingOnYou = attention.Toolbar;
        WaitingAnnouncer announcer = new(paths.InboxAnnouncedFile, notifier, () => attention.OwnerIsLooking, () => clock.UtcNow);
        registry.Add<IRefreshParticipant>(new InboxParticipant(inbox, panel, section, guests, announcer));

        TheseusLog.Information(
            "Inbox: desktop notifications {Notifications} (notifications in {Settings}); announced items kept in {Announced}",
            settings.Notifications ? "on" : "off", featureSettings.PathFor(InboxSettings.FeatureName), paths.InboxAnnouncedFile);
    }
}
