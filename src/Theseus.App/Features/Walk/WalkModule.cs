using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Settings;
using Theseus.Core.Walk;

namespace Theseus.App.Features.Walk;

/// <summary>
/// A card's stays in pack stages: moving a card into a stage claims the locks the stage holds and
/// moving it out gives them back, and while it is in a stage its session records the cases it walks.
/// With no pack stages it adds nothing.
/// </summary>
internal sealed class WalkModule : IFeatureModule
{
    public const int DrawerOrder = 30;

    public const string DrawerTitle = "Stage";

    public string Name => "Walk";

    /// <param name="stage">The stage the card on show is in, or empty when it is in none.</param>
    public static string SectionTitle(string stage) => stage.Length == 0 ? DrawerTitle : $"{DrawerTitle}: {stage}";

    public void Register(FeatureRegistry registry)
    {
        IPackStages stages = registry.Service<IPackStages>();

        if (stages.All.Count == 0)
        {
            TheseusLog.Information("Stage locks and cases are off: the pack declares no stages");

            return;
        }

        ISettingsStore settings = registry.Service<ISettingsStore>();
        BoardViewModel board = registry.Service<BoardViewModel>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();
        ISystemClock clock = registry.Service<ISystemClock>();

        WalkService service = new(stages, registry.Service<ILocks>(), registry.Service<ICardDataStore>(), registry.Service<ICardLog>(),
            registry.Service<ISessionMailbox>(), registry.Service<MessageKinds>(), clock);

        registry.Add(WalkService.Kind);

        foreach (IMcpTool tool in WalkTools.Create(service))
        {
            registry.Add(tool);
        }

        WalkDrawerSectionViewModel section = new(service,
            key => board.Card(key) is { } card ? new LockCard(card.Workstream.Key, card.Workstream.Title) : null,
            registry.Service<IRefreshRequests>(), clock, TimeZoneInfo.Local);

        drawer.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                _ = section.ShowCardAsync(drawer.Key, CancellationToken.None);
            }
        };

        registry.Add<ResourceDictionary>(new WalkResources());
        ChangingTitle title = new(DrawerTitle);

        section.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(WalkDrawerSectionViewModel.Heading))
            {
                title.Text = SectionTitle(section.Heading);
            }
        };

        registry.Add(new DrawerSectionRegistration(title, DrawerOrder, section));
        registry.Add<IRefreshParticipant>(new WalkParticipant(service, section, () => settings.Read().Lanes));

        TheseusLog.Information("Stage locks and cases are on for the stages {Stages}",
            string.Join(", ", stages.All.Select(stage => stage.HoldsLocks.Count == 0 ? stage.Name : $"{stage.Name} (holds {string.Join(", ", stage.HoldsLocks)})")));
    }
}
