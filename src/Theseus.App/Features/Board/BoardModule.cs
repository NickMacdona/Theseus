using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Features;
using Theseus.Core.Mcp;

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

        foreach (IMcpTool tool in WorkTimeTools.Create(registry.Service<WorkLog>(), attention.Read, () => clock.UtcNow))
        {
            registry.Add(tool);
        }

        ShellViewModel shell = registry.Service<ShellViewModel>();

        registry.Add<ResourceDictionary>(new BoardResources());
        registry.Add(new PanelRegistration("Live sessions", LiveSessionsPanelOrder,
            new LiveSessionsPanelViewModel(shell.Sessions, shell.ToggleSessionsPanelCommand)));
    }
}
