using System.Windows;
using System.Windows.Threading;
using Theseus.App.Features.Notes;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Mcp;
using Theseus.Core.Persistence;
using Theseus.Core.Refresh;
using Theseus.Core.Settings;

namespace Theseus.App.Features.Board;

/// <summary>What the board has always had, registered the way a new feature registers.</summary>
internal sealed class BoardModule : IFeatureModule
{
    public const int LiveSessionsPanelOrder = 0;

    public string Name => "Board";

    public void Register(FeatureRegistry registry)
    {
        ISystemClock clock = registry.Service<ISystemClock>();
        AttentionLog attention = registry.Service<AttentionLog>();
        IPlanStore plans = registry.Service<IPlanStore>();
        BoardStore boardStore = new(registry.Service<TheseusPaths>().BoardFile);
        PlanWorkstreams workstreams = new(plans, boardStore, registry.Service<ISettingsStore>());
        BoardViewModel board = registry.Service<BoardViewModel>();
        Dispatcher ui = Dispatcher.CurrentDispatcher;

        Workstream? Card(string key) =>
            workstreams.Read().FirstOrDefault(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase));

        // The file is already written; this only brings the card on show up to it, with no I/O on the UI thread.
        Task Show(string cardKey, string issue, CancellationToken cancellationToken) =>
            ui.InvokeAsync(() =>
            {
                if (board.Card(cardKey) is { } card && !JiraKeySelection.Shows(card.Workstream, issue))
                {
                    card.Workstream = JiraKeySelection.Adding(card.Workstream, issue);
                }
            }, DispatcherPriority.Normal, cancellationToken).Task;

        BoardCardIssues issues = new(workstreams.Read, boardStore, Show, () => clock.UtcNow);

        WhoAmIFacts whoAmI = new();
        registry.AddService(whoAmI);

        foreach (IMcpTool tool in WorkTimeTools.Create(registry.Service<WorkLog>(), Card, plans.PathFor, attention.Read,
                     issues, registry.Service<IRefreshRequests>(), () => clock.UtcNow, whoAmI: whoAmI))
        {
            registry.Add(tool);
        }

        ShellViewModel shell = registry.Service<ShellViewModel>();

        registry.Add<ResourceDictionary>(new BoardResources());
        registry.Add(new PanelRegistration("Live sessions", LiveSessionsPanelOrder,
            new LiveSessionsPanelViewModel(shell.Sessions, shell.ToggleSessionsPanelCommand)));
    }
}
